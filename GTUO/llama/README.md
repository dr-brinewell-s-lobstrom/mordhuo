# GTUO/llama

GTUO's model server: its launch settings, the G0b voice-tier benchmark, the prompt layers, and
results. Design and decisions live in `../../GTUO.md` (§7.6, §7.10, §11a); this file only says how
to run things.

It needs [llama.cpp](https://github.com/ggml-org/llama.cpp)'s `llama-server` and a GGUF model (the
one `voice.json` names, Qwen3.5-4B Q4_K_M). Say where they are in `voice.local.json` (and
`g0b.local.json` for the benchmark) beside these files, git-ignored; its keys replace the shared
ones:

```json
{ "llama_server": "D:/llama.cpp/llama-server.exe", "models_dir": "D:/models" }
```

| File | Is |
|---|---|
| `g0b.json` | Settings: the llama-server binary and the model folder (from `g0b.local.json`), port 8090, slots, sampling per model family |
| `g0b.py` | The benchmark. Starts llama-server per model, runs the test conversations and parallel streams, stops it. Options: `--cram`, `--no-kvu`, `--no-grammar`, `--server-arg`, `--tag` |
| `voice.json` | The live voice tier's settings (paths from `voice.local.json`): model (Qwen3.5-4B), port 8090, slots, sampling, and the game server's voice link (127.0.0.1:2597) |
| `serve.py` | Runs GTUO's llama-server with `voice.json`, behind an API key (made on first start and kept in `voice.local.json`; the brokers and `corpus/pregen.py` send it, `g0b.py` makes its own per run; restart the brokers after a new key), in its own window until Ctrl-C (`python -I GTUO/llama/serve.py`) |
| `broker.py` | Links the game server's voice link to the model server: builds the prompt, streams clauses back, reconnects by itself (`python -I GTUO/llama/broker.py`; `--game-port N` for a test stand-in, `--label NAME` for its log files' name) |
| `logs/` | The brokers' logs, a pair a day per shard (`local-`, `droplet-`): `.log`, what townsfolk heard, said and did and why (the server's trace notes, with each model answer); `.jsonl`, every model call whole. Not in git (players' words); kept 30 days |
| `fake_server.py` | A stand-in game server for testing the broker alone: `python -I fake_server.py 2598 <persona.json>` with `broker.py --game-port 2598` |
| `probe.py` | Raw server decode: N parallel long generations (`python -I probe.py <llama-server.exe> <model.gguf> 8`), run from a scratch folder; writes `probe-server.log` there |
| `prompts/world.md`, `vocabulary.md`, `task-talk.md` | Prompt layers 1–3 (GTUO.md §7.10) |
| `prompts/talk.gbnf` | The grammar holding TALK output to an action line and a speech line |
| `prompts/g0b-cases.json` | Six personas and twenty player lines, each with what a good answer looks like |
| `results/<stamp>/` | `summary.md` (table and every answer), one `.json` and one server log per model |

Run (native Python, from the `mordhuo` folder):

```
python -I GTUO/llama/g0b.py --smoke     # one model, three cases: checks the harness
python -I GTUO/llama/g0b.py             # every model in g0b.json
python -I GTUO/llama/g0b.py --models qwen3.5-4b-q6k
```

It refuses to start while any `llama-server.exe` is running: BNG's server holds the GPU.
