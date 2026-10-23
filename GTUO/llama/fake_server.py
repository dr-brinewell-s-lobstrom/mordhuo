"""Stand-in for GTUO.dll's voice link: accepts the broker on a port, sends talk requests, prints replies."""
import json, socket, sys, time
port, persona_path = int(sys.argv[1]), sys.argv[2]
p = json.load(open(persona_path, encoding="utf-8"))
srv = socket.socket(); srv.setsockopt(socket.SOL_SOCKET, socket.SO_REUSEADDR, 1)
srv.bind(("127.0.0.1", port)); srv.listen(1); srv.settimeout(30)
conn, _ = srv.accept(); f = conn.makefile("rwb")
history = []
for i, line in enumerate(["You look worried, miss. Can I help?", "What do you think of Lord British's new taxes?", "I saw a grey cat with a white chest by the stables!"], 1):
    req = {"t": "talk", "id": i, "conv": "1001", "name": p["Name"], "card": p["Card"], "scene": p["Scene"],
           "history": history, "player": line, "sees": "You are speaking with Wren."}
    t0 = time.perf_counter(); f.write((json.dumps(req) + "\n").encode()); f.flush()
    print(f"> {line}")
    while True:
        m = json.loads(f.readline())
        dt = time.perf_counter() - t0
        if m["t"] == "clause": print(f"  {dt:5.2f}s clause: {m['text']}")
        else:
            print(f"  {dt:5.2f}s {m['t']}: [{m.get('action')}] {m.get('text')}"); break
    history.append([line, f"action: {m.get('action')}\n{m.get('text')}"])
