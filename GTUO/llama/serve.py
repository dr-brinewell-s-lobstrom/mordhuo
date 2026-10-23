"""GTUO's model server (GTUO.md 7.6): llama-server with the voice model, in this window, until Ctrl-C.

The Captain starts and stops it (7.9: the GPU is his to spend). Settings from voice.json (and
voice.local.json).
    python -I GTUO/llama/serve.py
"""

import json
import os
import subprocess
import sys

HERE = os.path.dirname(os.path.abspath(__file__))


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

    running = subprocess.run(["tasklist", "/FI", "IMAGENAME eq llama-server.exe"], capture_output=True, text=True).stdout
    if "llama-server.exe" in running:
        sys.exit("A llama-server.exe is already running (BNG's, or another GTUO one). It holds the GPU: stop it first.")

    args = [
        cfg["llama_server"],
        "-m", os.path.join(cfg["models_dir"], cfg["model"]),
        "-ngl", "99",
        "-fa", "on",
        "-np", str(cfg["slots"]),
        "-kvu",
        "--kv-unified-per-slot", str(cfg["ctx_per_slot"]),
        "-cram", str(cfg["cache_ram_mib"]),
        "-rea", "off",
        # Players talk to this model (Captain: no tool ability, in case a conversation jailbreaks it).
        # llama-server's built-in tools are off unless --tools is given (never here), and the broker
        # offers none and runs nothing; pinned off too: the web UI and its MCP proxy.
        "--no-webui", "--no-webui-mcp-proxy",
        "--host", "127.0.0.1",
        "--port", str(cfg["port"]),
    ]
    print("GTUO voice model:", " ".join(args), flush=True)

    try:
        sys.exit(subprocess.call(args))
    except KeyboardInterrupt:
        pass


if __name__ == "__main__":
    main()
