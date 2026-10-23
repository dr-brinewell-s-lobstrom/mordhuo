"""Raw llama-server decode probe: N parallel long generations, short prompt."""
import concurrent.futures, http.client, json, subprocess, sys, time
exe, model, n = sys.argv[1], sys.argv[2], int(sys.argv[3])
extra = sys.argv[4:]
args = [exe, "-m", model, "-ngl", "99", "-fa", "on", "-np", "8", "-c", "32768", "-cram", "0",
        "-rea", "off", "--host", "127.0.0.1", "--port", "8090"] + extra
log = open("probe-server.log", "w")
p = subprocess.Popen(args, stdout=log, stderr=subprocess.STDOUT)
try:
    for _ in range(240):
        try:
            c = http.client.HTTPConnection("127.0.0.1", 8090, timeout=2); c.request("GET", "/health")
            if c.getresponse().status == 200: break
        except OSError: pass
        time.sleep(0.5)
    def go(i, stream):
        body = {"messages": [{"role": "user", "content": "Tell me a long story about a baker named %d." % i}],
                "max_tokens": 200, "temperature": 0.7, "top_k": 20, "stream": stream, "ignore_eos": True,
                "chat_template_kwargs": {"enable_thinking": False}}
        c = http.client.HTTPConnection("127.0.0.1", 8090, timeout=300)
        c.request("POST", "/v1/chat/completions", json.dumps(body), {"Content-Type": "application/json"})
        r = c.getresponse(); raw = r.read(); c.close()
        if stream:
            last = [l for l in raw.decode().split("\n") if '"timings"' in l]
            return json.loads(last[-1][6:])["timings"]["predicted_n"] if last else 0
        return json.loads(raw)["usage"]["completion_tokens"]
    for stream in (False, True):
        for k in (1, n):
            t0 = time.perf_counter()
            with concurrent.futures.ThreadPoolExecutor(k) as ex:
                toks = sum(ex.map(lambda i: go(i, stream), range(k)))
            dt = time.perf_counter() - t0
            print("stream=%s parallel=%d: %d tokens in %.2f s = %.1f tok/s" % (stream, k, toks, dt, toks / dt), flush=True)
finally:
    p.terminate(); p.wait(); log.close()
