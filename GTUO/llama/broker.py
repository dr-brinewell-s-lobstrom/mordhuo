"""GTUO's voice broker (GTUO.md 7.9): links the game server's voice link to the model server.

Connects out to the server (voice.json game_host:game_port; on the droplet, the end of an SSH forward),
reconnecting when it drops. For each "talk" request it builds the prompt from the four layers (7.10),
asks llama-server for an answer held to the TALK grammar, and streams it back a clause at a time, then
the finished answer with its action. Deterministic glue: the model writes lines, nothing else.

The Captain starts and stops it, like serve.py.
    python -I GTUO/llama/broker.py

The game server is not trusted (GTUO.md 7.9: the droplet's broker reads from the droplet, and a
compromised droplet could send anything). What comes in is only ever text for a prompt: each line is
capped, each request checked against a fixed shape (known type, integer id, strings and lists of
strings within set lengths) and dropped otherwise, requests are rate-limited and at most a few in
flight, and nothing from it is printed unescaped. The model request is built here alone: endpoint,
grammar, length and sampling are never taken from the game server.

Logs (GTUO/llama/logs/, one pair a day per game server: "local" on 2597, "droplet" on 2598, --label to name
another), so a session can be read back here, wherever the shard runs:
    <label>-YYYY-MM-DD.log     what townsfolk heard, said and did, and why (the server's trace notes, Trace.cs),
                               with every model answer: one readable line each, the voice host's clock
    <label>-YYYY-MM-DD.jsonl   every model call whole: the request's layer 4 (card once a file per persona,
                               scene, situation, memories, history, the line), the raw output and its timing:
                               what was asked and what came back, to tune the prompts by
The game server's notes are text like the rest: capped, escaped, rate-limited, and only ever written to a file.
"""

import http.client
import json
import os
import re
import socket
import sys
import threading
import time
import zlib

HERE = os.path.dirname(os.path.abspath(__file__))
PROMPTS = os.path.join(HERE, "prompts")
LOGS = os.path.join(HERE, "logs")
LOG_KEEP_DAYS = 30
LOG_MAX_BYTES = 256 * 1024 * 1024

SENTENCE_END = re.compile(r"[.!?](\s|$)")
LONG_CLAUSE_WORDS = 14

# What a request may hold (characters, list lengths): generous for GTUO's own requests, small enough that
# nothing sent can grow a prompt, the broker's memory or the model server's work without bound.
MAX_LINE_BYTES = 64 * 1024
FIELDS = {
    "talk": {"conv": 64, "name": 64, "card": 3000, "scene": 1000, "sees": 2000, "player": 400, "realm": 800,
             "kind": 8, "speaker": 64},
    "recall": {"name": 64, "card": 3000, "speaker": 64, "player": 400, "answer": 800},
    "trace": {"kind": 16, "npc": 64, "who": 64, "text": 2000},
}
MAX_HISTORY_TURNS = 12
MAX_HISTORY_LINE = 800
MAX_MEMORIES = 16
MAX_MEMORY = 400
MAX_IN_FLIGHT = 12
RATE_PER_SECOND = 8.0
RATE_BURST = 16.0
# Trace notes cost no model time, only a line in a file: a crowd's fight is a burst of them.
TRACE_RATE_PER_SECOND = 200.0
TRACE_RATE_BURST = 2000.0

# Control characters but newline and tab: never into a prompt, never to the terminal.
CONTROL = re.compile(r"[\x00-\x08\x0b-\x1f\x7f-\x9f]")


def clean(text, limit):
    """Text as it may go into a prompt: no control characters, within its limit."""
    return CONTROL.sub("", text)[:limit]


def checked(message):
    """The request, if it has the shape GTUO sends, cleaned; None for anything else."""
    if not isinstance(message, dict):
        return None
    kind = message.get("t")
    rid = message.get("id", 0) if kind == "trace" else message.get("id")
    if kind not in FIELDS or not isinstance(rid, int) or isinstance(rid, bool) or not 0 <= rid < 2 ** 31:
        return None
    req = {"t": kind, "id": rid}
    if kind == "trace":
        serial = message.get("serial", 0)
        req["serial"] = serial if isinstance(serial, int) and not isinstance(serial, bool) and 0 <= serial < 2 ** 32 else 0
    for field, limit in FIELDS[kind].items():
        value = message.get(field)
        if value is None:
            continue
        if not isinstance(value, str):
            return None
        req[field] = clean(value, limit)
    if kind == "talk":
        history = message.get("history") or []
        memories = message.get("memories") or []
        if not isinstance(history, list) or not isinstance(memories, list):
            return None
        req["history"] = []
        for turn in history[-MAX_HISTORY_TURNS:]:
            if not isinstance(turn, list) or len(turn) != 2 or not all(isinstance(x, str) for x in turn):
                return None
            req["history"].append([clean(turn[0], MAX_HISTORY_LINE), clean(turn[1], MAX_HISTORY_LINE)])
        if not all(isinstance(m, str) for m in memories):
            return None
        req["memories"] = [clean(m, MAX_MEMORY) for m in memories[-MAX_MEMORIES:]]
        # Which actions this one can take: only names the grammar knows; absent or empty, all of them.
        actions = message.get("actions")
        if actions is not None:
            if not isinstance(actions, list) or not all(isinstance(a, str) for a in actions):
                return None
            req["actions"] = [a for a in actions if a in ACTION_RULES]
    return req


# Each action as the grammar's act rule writes it (prompts/talk.gbnf); a request's "actions" picks from these.
ACTION_RULES = {
    "none": '"none"', "end": '"end"', "follow": '"follow"', "flee": '"flee"', "call_guards": '"call_guards"',
    "shove_and_leave": '"shove_and_leave"', "lead_to": '"lead_to " place', "give_quest": '"give_quest " quest',
    "advance_quest": '"advance_quest " step',
}
ACT_RULE = re.compile(r"^act    ::= \((?:.|\n)*?\)\n", re.M)


TOWARD_SPEAKER = 'toward ::= ( "others" | "speaker" )'


def speaker_token(speaker):
    """The speaker's name as the mood's target may be written (talk.gbnf): letters, spaces, ' and - only."""
    name = re.sub(r"[^A-Za-z '\-]", "", speaker or "").strip()
    return name or "speaker"


def grammar_for(grammar, actions, speaker=None):
    """The TALK grammar with its act rule cut to these actions (the request's, already checked), and the mood's
    target named: the speaker by name, or others."""
    grammar = grammar.replace(TOWARD_SPEAKER, 'toward ::= ( "others" | "%s" )' % speaker_token(speaker))
    if not actions:
        return grammar
    if "none" not in actions:
        actions = ["none"] + actions
    rule = "act    ::= ( " + " | ".join(ACTION_RULES[a] for a in actions) + " )\n"
    return ACT_RULE.sub(lambda m: rule, grammar, count=1)


def read(path):
    with open(path, encoding="utf-8") as f:
        return f.read()


class Broker:
    def __init__(self, cfg):
        self.cfg = cfg
        # Layers 1-3, identical in every request so the server reuses them from cache.
        self.prefix = "\n\n".join(read(os.path.join(PROMPTS, n)).strip()
                                  for n in ("world.md", "vocabulary.md", "task-talk.md"))
        self.grammar = read(os.path.join(PROMPTS, "talk.gbnf"))
        # The recall task (7.5): world and task only, no vocabulary, so a memory carries no tags.
        self.recall_prefix = "\n\n".join(read(os.path.join(PROMPTS, n)).strip()
                                         for n in ("world.md", "task-remember.md"))
        self.sock = None
        self.send_lock = threading.Lock()
        self.in_flight = threading.BoundedSemaphore(MAX_IN_FLIGHT)
        self.tokens = RATE_BURST
        self.refilled = time.monotonic()
        self.trace_tokens = TRACE_RATE_BURST
        self.trace_refilled = time.monotonic()
        self.dropped = 0
        self.book = Logbook(cfg["label"])

    # --- the game server ----------------------------------------------------------------------

    def run(self):
        while True:
            try:
                self.sock = socket.create_connection((self.cfg["game_host"], self.cfg["game_port"]), timeout=5)
                self.sock.settimeout(None)
                self.sock.setsockopt(socket.IPPROTO_TCP, socket.TCP_NODELAY, 1)
                log("connected to the game server at %s:%d" % (self.cfg["game_host"], self.cfg["game_port"]))
                self.book.line("broker", "broker", "connected to the game server at %s:%d" % (self.cfg["game_host"], self.cfg["game_port"]))
                self.listen()
            except OSError as e:
                if self.sock is not None:
                    log("game server link lost: %s" % e)
                    self.book.line("broker", "broker", "game server link lost: %s" % e)
            finally:
                if self.sock is not None:
                    try:
                        self.sock.close()
                    except OSError:
                        pass
                self.sock = None
            time.sleep(2)

    def listen(self):
        buffer = b""
        while True:
            data = self.sock.recv(65536)
            if not data:
                raise OSError("closed by the server")
            buffer += data
            while b"\n" in buffer:
                line, buffer = buffer.split(b"\n", 1)
                self.take(line)
            # A line that never ends is no request of GTUO's: the link is dropped, not buffered.
            if len(buffer) > MAX_LINE_BYTES:
                raise OSError("a line over %d bytes" % MAX_LINE_BYTES)

    def take(self, line):
        if len(line) > MAX_LINE_BYTES:
            return self.drop("a line over the limit")
        try:
            req = checked(json.loads(line.decode("utf-8")))
        except (ValueError, RecursionError):
            req = None
        if req is None:
            return self.drop("not a request GTUO sends")

        # A trace note: a line in the log, nothing more, on its own budget.
        if req["t"] == "trace":
            now = time.monotonic()
            self.trace_tokens = min(TRACE_RATE_BURST, self.trace_tokens + (now - self.trace_refilled) * TRACE_RATE_PER_SECOND)
            self.trace_refilled = now
            if self.trace_tokens < 1:
                return self.drop("trace notes over the rate limit")
            self.trace_tokens -= 1
            self.book.line(req.get("kind") or "note", req.get("npc") or "?", req.get("text") or "")
            return

        # At most RATE_PER_SECOND requests (bursts to RATE_BURST), and MAX_IN_FLIGHT at once.
        now = time.monotonic()
        self.tokens = min(RATE_BURST, self.tokens + (now - self.refilled) * RATE_PER_SECOND)
        self.refilled = now
        if self.tokens < 1 or not self.in_flight.acquire(blocking=False):
            self.send({"t": "error", "id": req["id"]})
            return self.drop("over the rate or in-flight limit")
        self.tokens -= 1

        work = self.answer if req["t"] == "talk" else self.recall
        threading.Thread(target=self.run_one, args=(work, req), daemon=True).start()

    def run_one(self, work, req):
        try:
            work(req)
        finally:
            self.in_flight.release()

    def drop(self, why):
        self.dropped += 1
        if self.dropped <= 20 or self.dropped % 1000 == 0:
            log("dropped a message from the game server (%s; %d so far)" % (why, self.dropped))

    def send(self, message):
        data = (json.dumps(message) + "\n").encode("utf-8")
        with self.send_lock:
            if self.sock is not None:
                try:
                    self.sock.sendall(data)
                except OSError:
                    pass

    # --- one answer ---------------------------------------------------------------------------

    def answer(self, req):
        rid = req["id"]
        t0 = time.perf_counter()
        # Who rules (the game server's, from its thrones) right after the world: it changes only when a
        # throne does, so the cached prefix holds.
        realm = req.get("realm")
        system = (self.prefix + ("\n\n# The realm now\n\n" + realm if realm else "")
                  + "\n\n# Your card\n\n" + (req.get("card") or "")
                  + "\n\n# Right now\n\n" + (req.get("scene") or "") + "\n" + (req.get("sees") or ""))
        memories = req["memories"]
        if memories:
            system += "\n\n# What you remember\n\n" + "\n".join("- " + m for m in memories)
        messages = [{"role": "system", "content": system}]
        for said, answered in req["history"]:
            messages.append({"role": "user", "content": said})
            messages.append({"role": "assistant", "content": answered})
        messages.append({"role": "user", "content": req.get("player") or ""})

        body = {
            "messages": messages,
            "stream": True,
            "max_tokens": self.cfg["max_tokens"],
            "cache_prompt": True,
            "grammar": grammar_for(self.grammar, req.get("actions"), req.get("speaker")),
            # Each townsperson keeps one slot, so its conversation's prompt is reused turn to turn; the
            # last slot is kept for recall requests, whose prompt is a different one.
            "id_slot": zlib.crc32((req.get("conv") or "").encode()) % max(1, self.cfg["slots"] - 1),
        }
        body.update(self.cfg["sampling"])
        if self.cfg.get("qwen_thinking_off"):
            body["chat_template_kwargs"] = {"enable_thinking": False}

        text = ""
        sent = 0
        first_clause = None
        try:
            conn = http.client.HTTPConnection("127.0.0.1", self.cfg["port"], timeout=30)
            conn.request("POST", "/v1/chat/completions", json.dumps(body), model_headers(self.cfg))
            resp = conn.getresponse()
            if resp.status != 200:
                raise OSError("model server HTTP %d" % resp.status)
            while True:
                line = resp.readline()
                if not line:
                    break
                line = line.decode("utf-8", "replace").strip()
                if not line.startswith("data: "):
                    continue
                if line[6:] == "[DONE]":
                    break
                for choice in json.loads(line[6:]).get("choices", []):
                    text += choice.get("delta", {}).get("content") or ""
                # Only the say: line is spoken (first or after the others, as the grammar has it), and only
                # up to a remember: written into it; send each finished clause as it arrives.
                said = say_line(text)
                if said is not None:
                    spoken, cut = split_inline_memory(said[0])
                    sent = self.flush_clauses(rid, spoken, sent, final=cut or said[1])
                    if sent and first_clause is None:
                        first_clause = time.perf_counter() - t0
            conn.close()
        except (OSError, ValueError) as e:
            log("request %d failed: %s" % (rid, e))
            self.send({"t": "error", "id": rid})
            self.book.line("model", req.get("name") or "?", "request %d failed: %s" % (rid, e))
            self.book.call(req, text, time.perf_counter() - t0, first_clause, error=str(e))
            return

        labelled = {}
        for l in text.split("\n"):
            label, sep, value = l.partition(": ")
            if sep and label in ("action", "mood", "say", "remember") and label not in labelled:
                labelled[label] = value
        speech = labelled.get("say", "")
        remember = (labelled.get("remember") or "").strip() or None
        # A small model sometimes writes its memory into the spoken line instead of on its own.
        speech, cut = split_inline_memory(speech)
        if cut:
            remember = remember or speech_memory(text)
        action = (labelled.get("action") or "").strip() or "none"
        mood = (labelled.get("mood") or "").strip() or None
        # "furious, toward Bruno" or "furious, toward others" (talk.gbnf): the feeling and its target go apart, the
        # target as "speaker" or "others", so a game server from before the target (the droplet until it is updated)
        # still reads the feeling as it always did.
        mood_at = None
        if mood and ", toward " in mood:
            mood, target = (x.strip() for x in mood.split(", toward ", 1))
            mood_at = "others" if target.lower() == "others" else "speaker"
        self.flush_clauses(rid, speech, sent, final=True)
        done = {"t": "done", "id": rid, "action": action, "text": speech.strip()}
        if mood:
            done["mood"] = mood
        if mood_at:
            done["moodAt"] = mood_at
        if remember:
            done["remember"] = remember
        self.send(done)
        took = time.perf_counter() - t0
        log("%d %-6s %.2fs [%s%s] %s%s" % (rid, req.get("name", ""), took, action,
                                          "" if mood in (None, "calm") else " " + mood, speech.strip(),
                                        "  (remember: %s)" % remember if remember else ""))
        # Chats are in the server's own notes already; a player's line gets the model's raw verdict here too.
        if req.get("kind") != "chat":
            self.book.line("model", req.get("name") or "?", 'to %s "%s": [%s] mood %s: %s (%.2f s, first clause %s)%s' % (
                req.get("speaker") or "?", req.get("player") or "", action, mood or "-", speech.strip(), took,
                "%.2f s" % first_clause if first_clause is not None else "-",
                "  (remember: %s)" % remember if remember else ""))
        self.book.call(req, text, took, first_clause)

    # --- one memory (7.5) --------------------------------------------------------------------

    def recall(self, req):
        """What the townsperson keeps from an exchange, in one line naming who, or nothing."""
        rid = req["id"]
        system = self.recall_prefix + "\n\n# Your card\n\n" + (req.get("card") or "")
        user = ('%s said to you: "%s"\nYou answered: "%s"'
                % (req.get("speaker") or "Someone", req.get("player") or "", req.get("answer") or ""))
        body = {
            "messages": [{"role": "system", "content": system}, {"role": "user", "content": user}],
            "max_tokens": 40,
            "cache_prompt": True,
            "grammar": 'root ::= [^\\n\\r"]+',
            "id_slot": self.cfg["slots"] - 1,
            "temperature": 0.0,
        }
        if self.cfg.get("qwen_thinking_off"):
            body["chat_template_kwargs"] = {"enable_thinking": False}

        text = ""
        try:
            conn = http.client.HTTPConnection("127.0.0.1", self.cfg["port"], timeout=30)
            conn.request("POST", "/v1/chat/completions", json.dumps(body), model_headers(self.cfg))
            resp = conn.getresponse()
            if resp.status == 200:
                text = json.loads(resp.read())["choices"][0]["message"]["content"].strip().strip('"')
            conn.close()
        except (OSError, ValueError, KeyError, IndexError) as e:
            log("recall %d failed: %s" % (rid, e))

        raw = text
        if text.lower().rstrip(".!").startswith("nothing"):
            text = ""
        self.send({"t": "recalled", "id": rid, "text": text})
        if text:
            log("%d %-6s remembers: %s" % (rid, req.get("name", ""), text))
        self.book.call(req, raw, None, None)

    def flush_clauses(self, rid, speech, sent, final):
        """Sends the clauses of speech[sent:] that are complete (all of it when final); returns the new offset."""
        while True:
            rest = speech[sent:]
            m = SENTENCE_END.search(rest)
            if m:
                cut = m.end()
            elif len(rest.split()) >= LONG_CLAUSE_WORDS and "," in rest:
                cut = rest.rindex(",") + 1
            elif final and rest.strip():
                cut = len(rest)
            else:
                return sent
            clause = rest[:cut].strip()
            if clause:
                self.send({"t": "clause", "id": rid, "text": clause})
            sent += cut


INLINE_MEMORY = re.compile(r"\s*\bremember:\s*", re.I)


def split_inline_memory(speech):
    """The spoken part of a say: line, and whether a remember: was written into it (and cut off)."""
    m = INLINE_MEMORY.search(speech)
    return (speech[:m.start()], True) if m else (speech, False)


def say_line(text):
    """The say: line's text so far, and whether it's finished (a line follows it); None before it starts."""
    at = 0 if text.startswith("say: ") else text.find("\nsay: ")
    if at < 0:
        return None
    start = at + (5 if at == 0 and text.startswith("say: ") else 6)
    end = text.find("\n", start)
    return (text[start:], False) if end < 0 else (text[start:end], True)


def speech_memory(text):
    """The memory written after an inline remember: in the say: line."""
    said = say_line(text)
    m = INLINE_MEMORY.search(said[0]) if said else None
    return said[0][m.end():].strip() if m else None


def escaped(message):
    """Game-server text and model output as one line, with no control characters left to act on."""
    return CONTROL.sub(lambda m: "\\x%02x" % ord(m.group()), str(message)).replace("\n", " / ")


def log(message):
    print(time.strftime("%H:%M:%S"), escaped(message), flush=True)


class Logbook:
    """The day's two files for one game server (see the module's docstring). Written from the link's thread
    and the answer threads alike, so behind a lock; each write opens, appends and closes, so nothing holds a
    file open (and a file can be read, copied or deleted while the broker runs)."""

    def __init__(self, label):
        self.label = re.sub(r"[^A-Za-z0-9_-]", "", label) or "game"
        self.lock = threading.Lock()
        self.cards = {}
        self.full = set()
        os.makedirs(LOGS, exist_ok=True)
        self.prune()

    def prune(self):
        cutoff = time.time() - LOG_KEEP_DAYS * 86400
        for name in os.listdir(LOGS):
            path = os.path.join(LOGS, name)
            if name.startswith(self.label + "-") and os.path.isfile(path) and os.path.getmtime(path) < cutoff:
                try:
                    os.remove(path)
                except OSError:
                    pass

    def write(self, suffix, text):
        path = os.path.join(LOGS, "%s-%s.%s" % (self.label, time.strftime("%Y-%m-%d"), suffix))
        with self.lock:
            try:
                if os.path.exists(path) and os.path.getsize(path) > LOG_MAX_BYTES:
                    if path not in self.full:
                        self.full.add(path)
                        log("%s is past %d MB: nothing more goes in it today" % (path, LOG_MAX_BYTES // 2 ** 20))
                    return
                with open(path, "a", encoding="utf-8", newline="\n") as f:
                    f.write(text)
            except OSError as e:
                log("could not write %s: %s" % (path, e))

    def line(self, kind, npc, text):
        stamp = time.strftime("%Y-%m-%d %H:%M:%S") + ".%03d" % (time.time() % 1 * 1000)
        self.write("log", "%s %-7s %s: %s\n" % (stamp, escaped(kind)[:16], escaped(npc)[:64], escaped(text)))

    def call(self, req, raw, took, first_clause, error=None):
        """A model call whole. A persona's card goes in once per file, then by its checksum."""
        record = {"at": time.strftime("%Y-%m-%d %H:%M:%S"), "t": req["t"], "id": req["id"]}
        for field, value in req.items():
            if field not in ("t", "id", "card"):
                record[field] = value
        card = req.get("card") or ""
        crc = "%08x" % zlib.crc32(card.encode())
        day = time.strftime("%Y-%m-%d")
        if card and self.cards.get(crc) != day:
            self.cards[crc] = day
            record["card"] = card
        record["card_crc"] = crc
        record["raw"] = raw
        if took is not None:
            record["seconds"] = round(took, 3)
        if first_clause is not None:
            record["first_clause_seconds"] = round(first_clause, 3)
        if error:
            record["error"] = error
        self.write("jsonl", json.dumps(record, ensure_ascii=False) + "\n")


def model_headers(cfg):
    """JSON, with the model server's API key (voice.local.json's api_key, made by serve.py) when there is one."""
    headers = {"Content-Type": "application/json"}
    if cfg.get("api_key"):
        headers["Authorization"] = "Bearer " + cfg["api_key"]
    return headers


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
    cfg = settings("voice")
    # --game-port N: link to another game server port (a test stand-in).
    if "--game-port" in sys.argv:
        cfg["game_port"] = int(sys.argv[sys.argv.index("--game-port") + 1])
    # --label NAME: what its log files are called; by default the shard its port belongs to.
    cfg["label"] = (sys.argv[sys.argv.index("--label") + 1] if "--label" in sys.argv
                    else {2597: "local", 2598: "droplet"}.get(cfg["game_port"], "port%d" % cfg["game_port"]))
    log("GTUO voice broker: model server 127.0.0.1:%d (%s), game server %s:%d, logs %s"
        % (cfg["port"], "API key" if cfg.get("api_key") else "no API key", cfg["game_host"], cfg["game_port"],
           os.path.join(LOGS, cfg["label"] + "-*")))
    try:
        Broker(cfg).run()
    except KeyboardInterrupt:
        pass


if __name__ == "__main__":
    sys.exit(main())
