"""Gossip about who rules (Captain, 2026-10-17): for each of Britain's people, one rumour about the lord on
the throne of Britain and one about Lord Blackthorn. Written with the names "Lord British" and "Lord
Blackthorn" (the first batch wrote "Mondain", renamed the same way); the server puts in whoever holds those rooms (Thrones.Rename), and tells them
only while someone does. Adds ruler_gossip and sanctum_gossip to config/people/britain.json; resumable.

    python -I GTUO/corpus/rulers.py
"""

import json
import os
import re
import sys
import threading
from concurrent.futures import ThreadPoolExecutor

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import pregen  # noqa: E402

SCHEMA = {
    "type": "object",
    "additionalProperties": False,
    "required": ["ruler_gossip", "sanctum_gossip"],
    "properties": {
        "ruler_gossip": {"type": "string", "minLength": 20, "maxLength": 170},
        "sanctum_gossip": {"type": "string", "minLength": 20, "maxLength": 170},
    },
}

TASK = """# Your task

You are told about one person of Britain. Write two rumours they would pass on, in their own words and
voice:
- ruler_gossip: about Lord British, who sits the throne in Castle British and taxes all trade with the
  merchants: his taxes, his temper, his doings, what folk say of him. Name him "Lord British".
- sanctum_gossip: about Lord Blackthorn, who sits the dark throne in Blackthorn's castle north of
  Britain and takes a cut of what the cutpurses and muggers steal: feared or scorned. Name him "Lord
  Blackthorn".
Each one sentence, true to Britannia, fit for all ages, no modern words.
"""


def main():
    with open(os.path.join(pregen.GTUO, "llama", "voice.json"), encoding="utf-8") as f:
        cfg = json.load(f)
    with open(os.path.join(pregen.GTUO, "config", "gtuo.json"), encoding="utf-8") as f:
        g = json.load(f)
    leak = re.compile(g["LeakPattern"])
    meta = re.compile(g["MetaPattern"], re.I)
    with open(os.path.join(pregen.GTUO, "llama", "prompts", "world.md"), encoding="utf-8") as f:
        system = f.read().strip() + "\n\n" + TASK
    with open(pregen.OUT, encoding="utf-8") as f:
        people = json.load(f)

    todo = [p for p in people if not p.get("ruler_gossip") or not p.get("sanctum_gossip")]
    print("%d people, %d to write" % (len(people), len(todo)), flush=True)
    lock = threading.Lock()
    counts = {"written": 0, "rejected": 0}

    def ask(person):
        user = "%s Speaks: %s. Temperament: %s." % (person["card"], person["speech"], person["temperament"])
        return pregen.ask(cfg, system, user, SCHEMA)

    def one(person):
        for _ in range(pregen.TRIES):
            try:
                out, _ = ask(person)
            except (OSError, ValueError, KeyError) as e:
                print("  %s: %s" % (person["id"], e), flush=True)
                continue
            out = {k: pregen.repaired(v) for k, v in out.items()}
            r, s = out["ruler_gossip"], out["sanctum_gossip"]
            if ("Lord British" not in r or "Blackthorn" not in s or any(pregen.MODERN.search(x) or pregen.UNFIT.search(x)
                    or meta.search(x) or leak.search(x) or "\n" in x for x in (r, s))):
                with lock:
                    counts["rejected"] += 1
                continue
            with lock:
                person["ruler_gossip"], person["sanctum_gossip"] = r, s
                counts["written"] += 1
                if counts["written"] % 50 == 0:
                    pregen.save({p["id"]: p for p in people})
                    print("  %d written" % counts["written"], flush=True)
            return

    with ThreadPoolExecutor(pregen.WORKERS) as pool:
        list(pool.map(one, todo))

    pregen.save({p["id"]: p for p in people})
    print("written %d, rejected %d" % (counts["written"], counts["rejected"]), flush=True)


if __name__ == "__main__":
    sys.exit(main())
