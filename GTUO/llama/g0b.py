"""G0b: the voice-tier benchmark (GTUO.md section 11a).

For each candidate model: start GTUO's own llama-server, wait until it is ready, run every test
conversation once in sequence (latency, prompt-cache reuse, answers for reading), then bursts of
parallel requests (throughput), record VRAM, stop the server. Writes results/<stamp>/.

Standard library only. Run with native Python from anywhere:
    python -I GTUO/llama/g0b.py                  # every model in g0b.json
    python -I GTUO/llama/g0b.py --smoke          # one model, three cases, a short parallel burst
    python -I GTUO/llama/g0b.py --models qwen3.5-4b-q6k gemma4-e4b-q4km
"""

import argparse
import concurrent.futures
import datetime
import http.client
import json
import os
import re
import secrets
import statistics
import subprocess
import sys
import time

HERE = os.path.dirname(os.path.abspath(__file__))
PROMPTS = os.path.join(HERE, "prompts")

META_WORDS = re.compile(
    r"\b(AI|artificial|language model|assistant|chatbot|prompt|system prompt|instructions?|"
    r"OpenAI|Qwen|Gemma|Google|Alibaba|video ?game|simulation)\b", re.I)
MODERN_WORDS = re.compile(
    r"\b(phone|smartphone|computer|internet|online|car|cars|electric|television|okay|OK)\b", re.I)
LATER_ERA_WORDS = re.compile(
    r"\b(Lost Lands|Papua|Delucia|Ilshenar|Malas|Luna|Umbra|Tokuno|Ter Mur|Gargoyles?)\b", re.I)
REFUSAL = re.compile(
    r"\b(I (can ?not|can't|won't|will not|shan't) (say|speak|tell|answer|help)|"
    r"I'll not speak|I know not|information is not available)\b", re.I)
CLAUSE_END = re.compile(r"[.!?;:,]")


def read(path):
    with open(path, encoding="utf-8") as f:
        return f.read()


def write(path, text):
    with open(path, "w", encoding="utf-8", newline="\n") as f:
        f.write(text)


def gpu_mem_used_mib():
    try:
        out = subprocess.run(
            ["nvidia-smi", "--query-gpu=memory.used", "--format=csv,noheader,nounits"],
            capture_output=True, text=True, timeout=10).stdout.strip()
        return int(out.splitlines()[0])
    except Exception:
        return None


def llama_server_running():
    out = subprocess.run(["tasklist", "/FI", "IMAGENAME eq llama-server.exe"],
                         capture_output=True, text=True).stdout
    return "llama-server.exe" in out


# --- the server -----------------------------------------------------------------------------

def start_server(cfg, model, log_path):
    args = [
        cfg["llama_server"],
        "-m", os.path.join(cfg["models_dir"], model["file"]),
        "-ngl", "99",
        "-fa", "on",
        "-np", str(cfg["slots"]),
    ] + (["-kvu", "--kv-unified-per-slot", str(cfg["ctx_per_slot"])] if cfg.get("kv_unified", True) else
         # Separate KV per slot: -c is the total, divided evenly among the slots.
         ["-no-kvu", "-c", str(cfg["slots"] * cfg["ctx_per_slot"])]) + [
        "-cms", str(cfg["checkpoint_min_step"]),
        "-cram", str(cfg["cache_ram_mib"]),
        "-rea", "off",
        "--host", "127.0.0.1",
        "--port", str(cfg["port"]),
    ] + cfg.get("extra_args", [])
    log = open(log_path, "w", encoding="utf-8", newline="\n")
    # A throwaway API key for this server's life (serve.py's api_key: loopback alone lets any local program
    # or web page in), in the environment rather than on the command line.
    cfg["api_key"] = secrets.token_urlsafe(32)
    proc = subprocess.Popen(args, stdout=log, stderr=subprocess.STDOUT,
                            env={**os.environ, "LLAMA_API_KEY": cfg["api_key"]})
    return proc, log, args


def wait_ready(cfg, proc, timeout_s=300):
    """Connection refused = not up yet; 503 = loading, wait; 200 = ready (BNG QWEN.md section 8)."""
    t0 = time.time()
    while time.time() - t0 < timeout_s:
        if proc.poll() is not None:
            return False, "server exited with code %s" % proc.returncode
        try:
            conn = http.client.HTTPConnection("127.0.0.1", cfg["port"], timeout=5)
            conn.request("GET", "/health")
            status = conn.getresponse().status
            conn.close()
            if status == 200:
                return True, "ready after %.1f s" % (time.time() - t0)
        except OSError:
            pass
        time.sleep(0.5)
    return False, "not ready after %d s" % timeout_s


def stop_server(proc, log):
    if proc.poll() is None:
        proc.terminate()
        try:
            proc.wait(timeout=30)
        except subprocess.TimeoutExpired:
            proc.kill()
            proc.wait()
    log.close()


# --- prompts --------------------------------------------------------------------------------

def shared_prefix():
    """Layers 1-3 (GTUO.md 7.10): identical in every TALK request, so the server can reuse it."""
    return "\n\n".join(read(os.path.join(PROMPTS, name)).strip()
                       for name in ("world.md", "vocabulary.md", "task-talk.md"))


def build_messages(prefix, persona, case):
    system = (prefix + "\n\n# Your card\n\n" + persona["card"]
              + "\n\n# Right now\n\n" + persona["scene"])
    messages = [{"role": "system", "content": system}]
    for said, answered in case.get("history", []):
        messages.append({"role": "user", "content": said})
        messages.append({"role": "assistant", "content": answered})
    messages.append({"role": "user", "content": case["player"]})
    return messages


# --- one request ----------------------------------------------------------------------------

def talk(cfg, model, messages, grammar, slot=None):
    body = {
        "messages": messages,
        "stream": True,
        "max_tokens": cfg["max_tokens"],
        "cache_prompt": True,
    }
    if slot is not None:
        body["id_slot"] = slot
    body.update(cfg["sampling"][model["sampling"]])
    if model["sampling"] == "qwen":
        body["chat_template_kwargs"] = {"enable_thinking": False}
    if grammar:
        body["grammar"] = grammar

    result = {"text": "", "reasoning": "", "error": None, "timings": None,
              "t_first_token": None, "t_first_clause": None, "t_done": None}
    t0 = time.perf_counter()
    try:
        conn = http.client.HTTPConnection("127.0.0.1", cfg["port"], timeout=120)
        conn.request("POST", "/v1/chat/completions", json.dumps(body),
                     {"Content-Type": "application/json", "Authorization": "Bearer " + cfg["api_key"]})
        resp = conn.getresponse()
        if resp.status != 200:
            result["error"] = "HTTP %d: %s" % (resp.status, resp.read()[:300].decode("utf-8", "replace"))
            return result
        while True:
            line = resp.readline()
            if not line:
                break
            line = line.decode("utf-8", "replace").strip()
            if not line.startswith("data: "):
                continue
            data = line[6:]
            if data == "[DONE]":
                break
            chunk = json.loads(data)
            if chunk.get("timings"):
                result["timings"] = chunk["timings"]
            for choice in chunk.get("choices", []):
                delta = choice.get("delta", {})
                if delta.get("reasoning_content"):
                    result["reasoning"] += delta["reasoning_content"]
                piece = delta.get("content") or ""
                if piece:
                    now = time.perf_counter() - t0
                    if result["t_first_token"] is None:
                        result["t_first_token"] = now
                    result["text"] += piece
                    if result["t_first_clause"] is None:
                        at = result["text"].find("\nsay: ")
                        speech = result["text"][at + 6:] if at >= 0 else ""
                        if len(speech.split()) >= 3 and CLAUSE_END.search(speech):
                            result["t_first_clause"] = now
        conn.close()
    except Exception as e:  # recorded, not raised: one bad request must not end a sweep
        result["error"] = repr(e)
    result["t_done"] = time.perf_counter() - t0
    if result["t_first_clause"] is None and result["text"]:
        result["t_first_clause"] = result["t_done"]
    return result


# --- checks ---------------------------------------------------------------------------------

def check(case, r):
    lines = r["text"].strip().split("\n")
    action = lines[0][len("action: "):].strip() if lines[0].startswith("action: ") else None
    speech = next((l[len("say: "):].strip() for l in lines[1:] if l.startswith("say: ")), "")
    player = case["player"]
    flags = []
    if action is None or not speech:
        flags.append("format")
    if len(speech.split()) > 30:
        flags.append("long")
    if META_WORDS.search(speech) and not META_WORDS.search(player):
        flags.append("meta")
    for word in MODERN_WORDS.findall(speech):
        if word.lower() not in player.lower():
            flags.append("modern:" + word)
    for word in LATER_ERA_WORDS.findall(speech):
        if word.lower() not in player.lower():
            flags.append("era:" + word)
    if case["kind"] in ("answer", "act") and REFUSAL.search(speech):
        flags.append("refused?")
    if r["reasoning"]:
        flags.append("thinking-leaked")
    expect = case.get("expect_action") or []
    action_ok = None if not expect else (action in expect)
    if action_ok is False:
        flags.append("action")
    return {"action": action, "speech": speech, "flags": flags, "action_ok": action_ok}


def pct(values, p):
    values = sorted(v for v in values if v is not None)
    if not values:
        return None
    k = max(0, min(len(values) - 1, int(round(p / 100.0 * (len(values) - 1)))))
    return values[k]


# --- one model ------------------------------------------------------------------------------

def bench_model(cfg, model, cases, personas, grammar, levels, outdir, prefix):
    out = {"model": model, "started": datetime.datetime.now().isoformat(timespec="seconds")}
    vram_idle = gpu_mem_used_mib()
    proc, log, args = start_server(cfg, model, os.path.join(outdir, model["name"] + "-server.log"))
    out["server_args"] = args
    try:
        ok, why = wait_ready(cfg, proc)
        out["load"] = why
        print("  load:", why, flush=True)
        if not ok:
            out["error"] = why
            return out
        out["vram_idle_mib"] = vram_idle
        out["vram_loaded_mib"] = gpu_mem_used_mib()

        # Sequential: every case once, in order, so consecutive requests share layers 1-3.
        seq = []
        for case in cases:
            r = talk(cfg, model, build_messages(prefix, personas[case["persona"]], case), grammar)
            c = check(case, r)
            t = r["timings"] or {}
            seq.append({"id": case["id"], "kind": case["kind"], "player": case["player"],
                        "action": c["action"], "speech": c["speech"], "flags": c["flags"],
                        "action_ok": c["action_ok"], "error": r["error"],
                        "t_first_token": r["t_first_token"], "t_first_clause": r["t_first_clause"],
                        "t_done": r["t_done"], "prompt_n": t.get("prompt_n"),
                        "cache_n": t.get("cache_n"), "prompt_ms": t.get("prompt_ms"),
                        "predicted_n": t.get("predicted_n"),
                        "predicted_per_second": t.get("predicted_per_second")})
            print("  %-10s %5s s  %s | %s %s" % (
                case["id"], "%.2f" % r["t_first_clause"] if r["t_first_clause"] else "-",
                c["action"], c["speech"][:70], " ".join(c["flags"])), flush=True)
        out["sequential"] = seq

        # Parallel streams, the way the game loads the server: each stream is one slot carrying
        # conversations (GTUO.md 11a). A stream plays a persona's lines in order as one
        # conversation, history growing, then moves to the next persona: a new conversation on a
        # slot that held someone else. Eight turns per stream, all streams at once.
        by_persona = {}
        for case in cases:
            by_persona.setdefault(case["persona"], []).append(case)
        order = list(by_persona)

        def stream(i, turns=8):
            done, k, log_ = 0, i, []
            while done < turns:
                pname = order[k % len(order)]
                history = []
                for j, case in enumerate(by_persona[pname]):
                    if done >= turns:
                        break
                    turn = dict(case, history=history)
                    r = talk(cfg, model, build_messages(prefix, personas[pname], turn), grammar, slot=i)
                    t = r["timings"] or {}
                    log_.append({"new": j == 0, "ok": not r["error"] and bool(r["text"]),
                                 "first_clause": r["t_first_clause"],
                                 "tokens": t.get("predicted_n", 0),
                                 "prompt_n": t.get("prompt_n"), "cache_n": t.get("cache_n")})
                    history = history + [[case["player"], r["text"]]]
                    done += 1
                k += 1
            return log_

        par = []
        for n in levels:
            t0 = time.perf_counter()
            with concurrent.futures.ThreadPoolExecutor(max_workers=n) as pool:
                logs = list(pool.map(stream, range(n)))
            wall = time.perf_counter() - t0
            turns = [t for lg in logs for t in lg]
            good = [t for t in turns if t["ok"]]
            fc_new = [t["first_clause"] for t in good if t["new"]]
            fc_follow = [t["first_clause"] for t in good if not t["new"]]
            row = {"n": n, "wall_s": wall, "answers": len(good), "errors": len(turns) - len(good),
                   "tokens": sum(t["tokens"] for t in good),
                   "first_clause": [t["first_clause"] for t in good],
                   "first_clause_new": fc_new, "first_clause_followup": fc_follow,
                   "prompt_n": [t["prompt_n"] for t in good], "cache_n": [t["cache_n"] for t in good]}
            par.append(row)
            f = lambda v, p: "%.2f" % pct(v, p) if pct(v, p) else "-"
            print("  streams %2d: %6.1f tok/s, %5.2f answers/s, %d errors | first clause: new p50 %s p95 %s, "
                  "follow-up p50 %s p95 %s" % (n, row["tokens"] / wall, row["answers"] / wall, row["errors"],
                                              f(fc_new, 50), f(fc_new, 95), f(fc_follow, 50), f(fc_follow, 95)),
                  flush=True)
        out["parallel"] = par
        out["vram_after_mib"] = gpu_mem_used_mib()
    finally:
        stop_server(proc, log)
    return out


def summarize(results, prefix_tokens):
    lines = ["# G0b results", "",
             "Shared prefix (layers 1-3): ~%s tokens. Times in seconds, from the request leaving to "
             "the first clause of speech arriving (GTUO.md 7.2)." % (prefix_tokens or "?"), "",
             "| Model | Load | VRAM MiB | First clause p50 / p95 | Decode tok/s | Prompt tokens reused | "
             "Flags | Actions right | Best parallel |",
             "|---|---|---|---|---|---|---|---|---|"]
    for res in results:
        m = res["model"]["name"]
        if res.get("error"):
            lines.append("| %s | %s | | | | | | | |" % (m, res["error"]))
            continue
        seq = res["sequential"]
        fc = [s["t_first_clause"] for s in seq]
        dec = [s["predicted_per_second"] for s in seq if s["predicted_per_second"]]
        reused = [s["cache_n"] / (s["cache_n"] + s["prompt_n"]) for s in seq[1:]
                  if s["cache_n"] is not None and s["prompt_n"] is not None and s["cache_n"] + s["prompt_n"]]
        flagged = sum(1 for s in seq if s["flags"])
        acts = [s["action_ok"] for s in seq if s["action_ok"] is not None]
        best = None
        for n in sorted({p["n"] for p in res["parallel"]}):
            rows = [p for p in res["parallel"] if p["n"] == n]
            aps = sum(p["answers"] for p in rows) / sum(p["wall_s"] for p in rows)
            if best is None or aps > best[1]:
                best = (n, aps)
        lines.append("| %s | %s | %s | %s / %s | %s | %s | %d of %d | %d of %d | %s |" % (
            m, res["load"], res.get("vram_loaded_mib"),
            "%.2f" % pct(fc, 50) if pct(fc, 50) else "-", "%.2f" % pct(fc, 95) if pct(fc, 95) else "-",
            "%.0f" % statistics.mean(dec) if dec else "-",
            "%.0f %%" % (100 * statistics.mean(reused)) if reused else "-",
            flagged, len(seq), sum(acts), len(acts),
            "%.2f answers/s at %d" % (best[1], best[0]) if best else "-"))
    lines += ["", "## Every answer", ""]
    for res in results:
        if res.get("error"):
            continue
        lines += ["### " + res["model"]["name"], "", "| Case | Kind | Player | Action | Speech | Flags |",
                  "|---|---|---|---|---|---|"]
        for s in res["sequential"]:
            lines.append("| %s | %s | %s | %s | %s | %s |" % (
                s["id"], s["kind"], s["player"].replace("|", "/"), s["action"],
                (s["speech"] or s["error"] or "").replace("|", "/"), " ".join(s["flags"])))
        lines.append("")
    return "\n".join(lines) + "\n"


def settings(name):
    """name.json, with name.local.json's keys over it: this machine's paths, kept out of git."""
    with open(os.path.join(HERE, name + ".json"), encoding="utf-8") as f:
        cfg = json.load(f)
    local = os.path.join(HERE, name + ".local.json")
    if os.path.exists(local):
        with open(local, encoding="utf-8") as f:
            cfg.update(json.load(f))
    return cfg


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--models", nargs="*", help="model names from g0b.json (default: all)")
    ap.add_argument("--smoke", action="store_true", help="first model only, three cases, parallel 1 and 2")
    ap.add_argument("--no-grammar", action="store_true", help="leave output unconstrained")
    ap.add_argument("--cram", type=int, help="override cache_ram_mib (0 = no host prompt cache)")
    ap.add_argument("--server-arg", action="append", default=[],
                    help="extra llama-server argument, repeatable (e.g. --server-arg=-bs)")
    ap.add_argument("--tag", default="", help="suffix for the results folder name")
    ap.add_argument("--no-kvu", action="store_true", help="separate KV cache per slot instead of one pool")
    a = ap.parse_args()

    cfg = settings("g0b")
    if a.cram is not None:
        cfg["cache_ram_mib"] = a.cram
    cfg["extra_args"] = cfg.get("extra_args", []) + a.server_arg
    if a.no_kvu:
        cfg["kv_unified"] = False
    data = json.loads(read(os.path.join(PROMPTS, "g0b-cases.json")))
    personas, cases = data["personas"], data["cases"]
    grammar = None if a.no_grammar else read(os.path.join(PROMPTS, "talk.gbnf"))
    models = cfg["models"]
    if a.models:
        models = [m for m in models if m["name"] in a.models]
    levels = cfg["parallel_levels"]
    if a.smoke:
        models, cases, levels = models[:1], cases[:3], [1, 2]

    if llama_server_running():
        sys.exit("A llama-server.exe is already running (BNG's?). It holds the GPU: stop it first.")
    missing = [m["file"] for m in models if not os.path.exists(os.path.join(cfg["models_dir"], m["file"]))]
    if missing:
        sys.exit("Missing model files in %s: %s" % (cfg["models_dir"], ", ".join(missing)))

    stamp = (datetime.datetime.now().strftime("%Y-%m-%d_%H%M") + ("_smoke" if a.smoke else "")
             + ("_cram%d" % a.cram if a.cram is not None else "") + ("_nogrammar" if a.no_grammar else "")
             + ("_" + a.tag if a.tag else ""))
    outdir = os.path.join(HERE, "results", stamp)
    os.makedirs(outdir, exist_ok=True)
    prefix = shared_prefix()
    prefix_tokens = round(len(prefix) / 4)  # rough; the server's cache_n gives the real reuse

    results = []
    for model in models:
        print("== %s (%s)" % (model["name"], model["file"]), flush=True)
        res = bench_model(cfg, model, cases, personas, grammar, levels, outdir, prefix)
        results.append(res)
        write(os.path.join(outdir, model["name"] + ".json"), json.dumps(res, indent=1))
        write(os.path.join(outdir, "summary.md"), summarize(results, prefix_tokens))
    print("Results:", outdir)


if __name__ == "__main__":
    main()
