"""The people of Britain (GTUO.md 9.1, G4): a reservoir of individual townsfolk for the Director.

The code decides who exists (each person's type, sex and name: from config/townsfolk.json's types in
proportion to their weights, and ModernUO's own name lists), so the mix is even and nobody is twice; the
model writes who they are, held by a JSON schema: age, a card in the house style, home, family,
temperament and speech, a few opinions and bits of gossip (for townsfolk talking to each other), their
own greetings, farewells, fillers and cries for help, and how much of the day's news they take in
(curiosity, for the Chronicle, Ruling 37). A validator throws out anything modern, out of character,
naming the game's internals, too long or a near-copy of another; each slot gets a few tries.

Writes GTUO/config/people/britain.json (installed with the rest of config/ and shipped to the
droplet), and is resumable: slots already written are kept. Needs the voice model server (serve.py).

    python -I GTUO/corpus/pregen.py [--total 500] [--only TYPE] [--smoke]
"""

import argparse
import http.client
import json
import os
import random
import re
import sys
import threading
import time
from concurrent.futures import ThreadPoolExecutor

HERE = os.path.dirname(os.path.abspath(__file__))
GTUO = os.path.dirname(HERE)
MORDHUO = os.path.dirname(GTUO)
NAMES = os.path.join(MORDHUO, "repos", "ModernUO", "Distribution", "Data", "names.json")
OUT = os.path.join(GTUO, "config", "people", "britain.json")

SEED = 1497  # the people are the same people each run: names and types are drawn from this
TRIES = 4
WORKERS = 7  # one slot of the server's eight is left for the live voice

SCHEMA = {
    "type": "object",
    "additionalProperties": False,
    "required": ["age", "card", "home", "family", "temperament", "speech", "opinions", "gossip",
                 "greet", "farewell", "name_line", "fillers", "attacked", "curiosity"],
    "properties": {
        "age": {"type": "string", "enum": ["young", "middle-aged", "old"]},
        "card": {"type": "string", "minLength": 80, "maxLength": 420},
        "home": {"type": "string", "minLength": 6, "maxLength": 90},
        "family": {"type": "string", "minLength": 4, "maxLength": 110},
        "temperament": {"type": "string", "minLength": 3, "maxLength": 60},
        "speech": {"type": "string", "minLength": 3, "maxLength": 90},
        "opinions": {"type": "array", "minItems": 2, "maxItems": 2, "items": {"type": "string", "minLength": 10, "maxLength": 140}},
        "gossip": {"type": "array", "minItems": 2, "maxItems": 3, "items": {"type": "string", "minLength": 10, "maxLength": 160}},
        "greet": {"type": "array", "minItems": 2, "maxItems": 2, "items": {"type": "string", "minLength": 2, "maxLength": 90}},
        "farewell": {"type": "array", "minItems": 2, "maxItems": 2, "items": {"type": "string", "minLength": 2, "maxLength": 80}},
        "name_line": {"type": "string", "minLength": 4, "maxLength": 100},
        "fillers": {"type": "array", "minItems": 2, "maxItems": 2, "items": {"type": "string", "minLength": 1, "maxLength": 40}},
        "attacked": {"type": "array", "minItems": 2, "maxItems": 2, "items": {"type": "string", "minLength": 2, "maxLength": 60}},
        "curiosity": {"type": "integer", "minimum": 1, "maximum": 5},
    },
}

TASK = """# Your task

Invent one ordinary person of Britain, for a living town. You are told their name, whether a man or a
woman, and what kind of person they are. Make them their own: a particular temperament, a detail of
their daily life, something they care about. Fit for all ages, true to Britannia, no modern words.
Britannians swear by the Virtues, by Lord British or by the moons, never by God or the Lord. Their
lines match how they speak: if they say "thee" and "thou", their lines do; if not, they don't. Money
is gold pieces only.

Write JSON with these fields:
- age: young, middle-aged or old
- card: two or three sentences in the third person, beginning with their name, then who they are and
  their temperament, ending with how they speak. Like: "Mirabel, a young woman of Britain who keeps a
  small bakery on the north road. Warm, flustered, a little frantic just now. Speaks quickly and
  simply." Do not say how they react to trouble.
- home: where in Britain they live, a short phrase (no street names)
- family: who they live with or care for, a short phrase
- temperament: three or four words
- speech: how they talk, a short phrase
- opinions: two things they think, in their own words, about life in Britain
- gossip: two or three rumours they would pass on about everyday Britain (trades, neighbours, prices,
  the weather, travellers, the dungeons), in their own words; never about Lord British himself
- greet: two ways they say hello, in their own words
- farewell: two ways they say goodbye
- name_line: how they tell someone their name, in their own words, saying the name
- fillers: two short sounds or words they make while thinking ("Hmm...", "Well now...")
- attacked: two short cries when someone attacks them
- curiosity: 1 to 5, how much of the town's news they take in (5: they hear everything)
"""

MODERN = re.compile(r"\b(okay|ok|guys?|cool|awesome|phones?|internet|computers?|dollars?|cents?|police|cops?|guns?|"
                    r"cars?|trucks?|tv|television|movies?|e-?mail|online|robots?|electric\w*|plastic|weekend|"
                    r"minutes? ago|hours? ago|mom|dad|kids?|tourists?|weather ?m[ae]n|gods?|by the lord|"
                    r"hands where i can see|teenagers?)\b", re.I)
UNFIT = re.compile(r"\b(fuck\w*|shit\w*|bitch\w*|bastard\w*|whore\w*|slut\w*|sex\w*|rape\w*|naked|drugs?)\b", re.I)


def load_types():
    with open(os.path.join(GTUO, "config", "townsfolk.json"), encoding="utf-8") as f:
        return json.load(f)["Types"]


def load_names():
    with open(NAMES, encoding="utf-8") as f:
        lists = {x["type"]: x["names"] for x in json.load(f) if x.get("type") in ("male", "female")}
    return lists["male"], lists["female"]


def slots(types, total):
    """Who exists: (id, type, female, name), the same every run."""
    rng = random.Random(SEED)
    male, female = load_names()
    used = set()
    weight = sum(max(1, t["Weight"]) for t in types)
    out = []

    for t in types:
        count = max(12, round(total * max(1, t["Weight"]) / weight))
        for i in range(count):
            is_female = rng.random() < t.get("FemaleChance", 0.5)
            pool = female if is_female else male
            name = rng.choice(pool)
            while name in used:
                name = rng.choice(pool)
            used.add(name)
            out.append(("%s.%02d" % (t["Id"], i + 1), t, is_female, name, rng.choice(DETAILS)))

    return out


def title_of(t, female):
    return (t.get("TitleFemale") if female else t.get("TitleMale")) or t["Title"]


def prompt_for(t, female, name, detail):
    kind = t["Card"].replace("{name}", name)
    kind = re.sub(r"\s*Reaction to trouble:.*$", "", kind)
    return ("Name: %s\nA %s\nWhat kind of person: %s (%s). The type's own description, to make your own: %s\n"
            "One thing about them, to build on: %s."
            % (name, "woman" if female else "man", title_of(t, female)[4:], t["Id"].replace("_", " "), kind, detail))


def card_words(card, name):
    """A card's words but the name, for telling near-copies apart."""
    return set(re.sub(r"\W+", " ", card[len(name):].lower()).split())


# The model's habits stronger than the prompt, mended rather than thrown away: Britannians have the
# Virtues, not God, and gold pieces, not pennies.
REPAIRS = [
    (re.compile(r"\bthank god\b", re.I), "thank the Virtues"),
    (re.compile(r"\bgod\b"), "the Virtues"),
    (re.compile(r"\bGod\b"), "the Virtues"),
    (re.compile(r"\b(pennies|shillings|coppers|(silver|copper) (coins|pieces))\b", re.I), "gold pieces"),
    (re.compile(r"\b(penny|shilling|(silver|copper) (coin|piece))\b", re.I), "gold piece"),
    # "assistant" is the out-of-character filter's word (an AI assistant); a baker's has an apprentice.
    (re.compile(r"\bassistants\b", re.I), "apprentices"),
    (re.compile(r"\bassistant\b", re.I), "apprentice"),
]

# One thing about each person, drawn by the code, so people of a type don't come out alike.
DETAILS = [
    "new to Britain from Minoc", "new to Britain from Trinsic", "new to Britain from Vesper", "born and raised in Britain",
    "sings while working", "saving to buy a cottage", "owes money to a moneylender", "recently widowed",
    "newly married", "has a sickly child at home", "keeps a dog that follows everywhere", "afraid of the dark",
    "dreams of becoming an adventurer", "lost a brother in the dungeon of Despise", "devout follower of Compassion",
    "devout follower of Honesty", "a little hard of hearing", "walks with a limp from an old fall", "very superstitious",
    "collects odd stones", "a terrible cook", "an early riser who naps at noon", "proud of a famous grandparent",
    "quarrelling with a neighbour", "secretly in love with someone at the market", "suspicious of mages",
    "fascinated by the moongates", "afraid of horses", "keeps bees", "writes poems nobody reads",
    "fond of a drink after work", "never drinks", "always hungry", "counts every coin twice", "generous to a fault",
    "tells the same story too often", "worried about the price of bread", "wants to see the sea at Jhelom",
    "once met a famous adventurer", "distrusts the town watch", "hopes to join a guild", "nursing an old grudge",
    "laughs easily", "rarely smiles", "nervous around strangers", "loves a good argument", "quick to apologise",
    "fond of riddles", "missing a front tooth", "ambitious, wants a shop of their own",
]


def repaired(value):
    if isinstance(value, list):
        return [repaired(v) for v in value]
    if not isinstance(value, str):
        return value
    for pattern, wording in REPAIRS:
        value = pattern.sub(wording, value)
    # "The Virtues keep thee" at the start of a line.
    return re.sub(r"(^|[.!?]\s+)the Virtues", lambda m: m.group(1) + "The Virtues", value)


def bad(person, name, gtuo, cards):
    """Why a written person won't do, or None."""
    texts = [person["card"], person["home"], person["family"], person["temperament"], person["speech"],
             person["name_line"]] + person["opinions"] + person["gossip"] + person["greet"] + person["farewell"] \
            + person["fillers"] + person["attacked"]
    for text in texts:
        if MODERN.search(text):
            return "modern word: %r" % MODERN.search(text).group(0)
        if UNFIT.search(text):
            return "unfit word"
        if gtuo["meta"].search(text) or gtuo["leak"].search(text):
            return "out of character or internals: %r" % text[:60]
        if "{" in text or "}" in text or "\n" in text:
            return "markup"
    if not person["card"].startswith(name):
        return "card doesn't begin with the name"
    if name.lower() not in person["name_line"].lower():
        return "name line doesn't say the name"
    if re.search(r"reaction to trouble", person["card"], re.I):
        return "reaction in the card"
    if re.search(r"\blord british\b", " ".join(person["gossip"]), re.I):
        return "gossip about Lord British"
    words = card_words(person["card"], name)
    for other in cards:
        if len(words & other) >= 0.6 * len(words | other):
            return "near-copy of another card"
    return None


def ask(cfg, system, user, schema=None):
    body = {
        "messages": [{"role": "system", "content": system}, {"role": "user", "content": user}],
        "max_tokens": 700,
        "temperature": 0.9,
        "top_p": 0.95,
        "top_k": 40,
        "presence_penalty": 0.6,
        "response_format": {"type": "json_schema", "json_schema": {"name": "person", "schema": schema or SCHEMA}},
        "chat_template_kwargs": {"enable_thinking": False},
    }
    conn = http.client.HTTPConnection("127.0.0.1", cfg["port"], timeout=120)
    headers = {"Content-Type": "application/json"}
    if cfg.get("api_key"):
        headers["Authorization"] = "Bearer " + cfg["api_key"]
    conn.request("POST", "/v1/chat/completions", json.dumps(body), headers)
    resp = conn.getresponse()
    data = json.loads(resp.read())
    conn.close()
    if resp.status != 200:
        raise OSError("model server HTTP %d: %s" % (resp.status, str(data)[:200]))
    return json.loads(data["choices"][0]["message"]["content"]), data.get("usage", {}).get("completion_tokens", 0)


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--total", type=int, default=500)
    ap.add_argument("--only")
    ap.add_argument("--smoke", action="store_true", help="three people, printed, nothing written")
    ap.add_argument("--verbose", action="store_true", help="say why each rejected person was")
    args = ap.parse_args()

    with open(os.path.join(GTUO, "llama", "voice.json"), encoding="utf-8") as f:
        cfg = json.load(f)
    # This machine's paths and the model server's API key (serve.py), over the shared settings.
    local = os.path.join(GTUO, "llama", "voice.local.json")
    if os.path.exists(local):
        with open(local, encoding="utf-8") as f:
            cfg.update(json.load(f))
    with open(os.path.join(GTUO, "config", "gtuo.json"), encoding="utf-8") as f:
        g = json.load(f)
    gtuo = {"meta": re.compile(g["MetaPattern"], re.I), "leak": re.compile(g["LeakPattern"])}
    with open(os.path.join(GTUO, "llama", "prompts", "world.md"), encoding="utf-8") as f:
        system = f.read().strip() + "\n\n" + TASK

    everyone = slots(load_types(), args.total)
    if args.only:
        everyone = [s for s in everyone if s[1]["Id"] == args.only]
    if args.smoke:
        everyone = random.Random().sample(everyone, 3)

    done = {}
    if os.path.exists(OUT) and not args.smoke:
        with open(OUT, encoding="utf-8") as f:
            done = {p["id"]: p for p in json.load(f)}
    todo = [s for s in everyone if s[0] not in done]
    cards = [card_words(p["card"], p["name"]) for p in done.values()]
    lock = threading.Lock()
    stats = {"written": 0, "rejected": 0, "failed": 0, "tokens": 0}
    reasons = {}
    started = time.time()
    print("%d people, %d to write" % (len(everyone), len(todo)), flush=True)

    def one(slot):
        pid, t, female, name, detail = slot
        for _ in range(TRIES):
            try:
                person, tokens = ask(cfg, system, prompt_for(t, female, name, detail))
            except (OSError, ValueError, KeyError) as e:
                with lock:
                    stats["failed"] += 1
                print("  %s: %s" % (pid, e), flush=True)
                continue
            person = {k: repaired(v) for k, v in person.items()}
            with lock:
                stats["tokens"] += tokens
                why = bad(person, name, gtuo, cards)
                if why:
                    stats["rejected"] += 1
                    key = why.lower() if why.startswith(("modern", "out of")) else why.split(":")[0]
                    reasons[key] = reasons.get(key, 0) + 1
                    if args.verbose:
                        print("  %s: %s" % (pid, why), flush=True)
                    continue
                person = dict({"id": pid, "type": t["Id"], "name": name, "female": female,
                               "title": title_of(t, female)}, **person)
                done[pid] = person
                cards.append(card_words(person["card"], name))
                stats["written"] += 1
                if args.smoke:
                    print(json.dumps(person, indent=1, ensure_ascii=False), flush=True)
                elif stats["written"] % 25 == 0:
                    save(done)
                    print("  %d written, %d rejected, %.0f tok/s" % (stats["written"], stats["rejected"],
                                                                     stats["tokens"] / (time.time() - started)), flush=True)
                return
        print("  %s (%s): no acceptable person in %d tries" % (pid, name, TRIES), flush=True)

    with ThreadPoolExecutor(WORKERS) as pool:
        list(pool.map(one, todo))

    if not args.smoke:
        save(done)
    took = time.time() - started
    print("written %d, rejected %d (%s), failed %d; %d tokens in %.0f s (%.0f tok/s); %d people in %s"
          % (stats["written"], stats["rejected"], ", ".join("%s %d" % kv for kv in sorted(reasons.items())),
             stats["failed"], stats["tokens"], took, stats["tokens"] / max(1, took), len(done), OUT), flush=True)


def save(done):
    os.makedirs(os.path.dirname(OUT), exist_ok=True)
    people = sorted(done.values(), key=lambda p: p["id"])
    tmp = OUT + ".tmp"
    with open(tmp, "w", encoding="utf-8", newline="\n") as f:
        json.dump(people, f, indent=1, ensure_ascii=False)
        f.write("\n")
    os.replace(tmp, OUT)


if __name__ == "__main__":
    sys.exit(main())
