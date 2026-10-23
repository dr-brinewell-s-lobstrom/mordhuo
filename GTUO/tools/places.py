"""Britain's place graph (GTUO.md 5), from data the shard already has.

Places are the vendors' shops (each vendor spawner inside the town region, merged by trade and nearness,
named after the nearest shop sign), the town's fields and the graveyard (ModernUO's regions). Writes:
  GTUO/config/places/britain.json        the places: tag, kind, spoken name, location, vendors
  GTUO/llama/prompts/vocabulary.md       its place table (what the model may name), from the same list
  GTUO/llama/prompts/talk.gbnf           its place rule (what the grammar allows), likewise

Usage (from the mordhuo folder):  python -I GTUO/tools/places.py
"""

import json
import math
import os
import re
import struct
import sys

HERE = os.path.dirname(os.path.abspath(__file__))
GTUO = os.path.dirname(HERE)
MORDHUO = os.path.dirname(GTUO)
DIST = os.path.join(MORDHUO, "repos", "ModernUO", "Distribution")
UODATA = os.path.join(MORDHUO, "uodata")

# Britain's core (the TownRegion's rectangles east of the fields), and where its fields are.
TOWN = (1385, 1408, 1740, 1837)

# The trade a vendor spawner stands for, most telling first: a spawner with a Banker is the bank.
KINDS = [
    ("bank", {"Banker", "Minter"}), ("inn", {"InnKeeper"}), ("tavern", {"TavernKeeper", "Barkeeper"}),
    ("mage_shop", {"Mage", "MageGuildmaster", "Alchemist", "Herbalist", "Scribe"}),
    ("healer", {"Healer", "HealerGuildmaster"}),
    ("smithy", {"Blacksmith", "BlacksmithGuildmaster", "Armorer", "Weaponsmith"}),
    ("provisioner", {"Provisioner"}), ("bakery", {"Baker"}), ("butcher", {"Butcher"}),
    ("tailor", {"Tailor", "TailorGuildmaster", "Weaver"}), ("cobbler", {"Cobbler"}),
    ("jeweler", {"Jeweler"}), ("stables", {"AnimalTrainer"}), ("bowyer", {"Bowyer"}),
    ("carpenter", {"Carpenter", "Architect", "RealEstateBroker"}), ("tinker", {"TinkerGuildmaster"}),
    ("tanner", {"Tanner", "Furtrader"}), ("bard_hall", {"Bard", "BardGuildmaster", "hirebard"}),
    ("docks", {"HarborMaster", "Shipwright", "Fisherman", "hiresailor", "Mapmaker"}),
    ("merchants_hall", {"Merchant", "MerchantGuildmaster"}), ("miners_hall", {"MinerGuildmaster"}),
]

SPOKEN = {
    "bank": "the bank", "inn": "the inn", "tavern": "the tavern", "mage_shop": "the mage's shop",
    "healer": "the healer's", "smithy": "the smithy", "provisioner": "the provisioner's", "bakery": "the bakery",
    "butcher": "the butcher's", "tailor": "the tailor's", "cobbler": "the cobbler's", "jeweler": "the jeweler's",
    "stables": "the stables", "bowyer": "the bowyer's", "carpenter": "the carpenter's", "tinker": "the tinker's",
    "tanner": "the tanner's", "bard_hall": "the bards' hall", "docks": "the docks", "merchants_hall": "the merchants' hall",
    "miners_hall": "the miners' guild", "field": "the fields", "graveyard": "the graveyard",
}

MERGE_TILES = 8
SIGN_TILES = 10


def cliloc(path):
    """Cliloc.enu: [i32][i16] header, then entries of [i32 number][u8 flag][u16 length][utf-8 text]."""
    data = open(path, "rb").read()
    out, at = {}, 6
    while at + 7 <= len(data):
        number, _, length = struct.unpack_from("<iBH", data, at)
        at += 7
        out[number] = data[at:at + length].decode("utf-8", "replace")
        at += length
    return out


def in_town(x, y):
    return TOWN[0] <= x <= TOWN[2] and TOWN[1] <= y <= TOWN[3]


def kind_of(names):
    for kind, vendors in KINDS:
        if names & vendors:
            return kind
    return None


def main():
    names = cliloc(os.path.join(UODATA, "Cliloc.enu"))

    signs = []
    for line in open(os.path.join(DIST, "Data", "Mordhuo", "signs.cfg"), encoding="utf-8"):
        parts = line.split(maxsplit=5)
        if len(parts) == 6 and in_town(int(parts[2]), int(parts[3])):
            text = parts[5].strip()
            if text.startswith("#") and text[1:].isdigit():
                text = names.get(int(text[1:]), "")
            if text:
                signs.append((int(parts[2]), int(parts[3]), text))

    spawners = json.load(open(os.path.join(DIST, "Data", "Spawns", "mordhuo", "felucca", "Vendors.json"), encoding="utf-8"))
    found = []
    for s in spawners:
        x, y, z = s["location"]
        kind = kind_of({e["name"] for e in s["entries"]})
        if kind and in_town(x, y):
            found.append({"kind": kind, "x": x, "y": y, "z": z, "vendors": sorted({e["name"] for e in s["entries"]})})

    # One place per shop: spawners of a trade within MERGE_TILES of each other are one shop.
    places = []
    for f in found:
        near = next((p for p in places if p["kind"] == f["kind"]
                     and math.hypot(p["x"] - f["x"], p["y"] - f["y"]) <= MERGE_TILES), None)
        if near:
            near["vendors"] = sorted(set(near["vendors"]) | set(f["vendors"]))
        else:
            places.append(dict(f))

    # Regions: the fields and the graveyard.
    for r in json.load(open(os.path.join(DIST, "Data", "regions.json"), encoding="utf-8")):
        name = r.get("Name") or ""
        if r.get("Map") != "Felucca":
            continue
        if name.startswith("A ") and "Field in Britain" in name or name == "Britain Graveyard":
            g = r.get("GoLocation") or {}
            places.append({"kind": "graveyard" if "Graveyard" in name else "field",
                           "x": g.get("x"), "y": g.get("y"), "z": g.get("z", 0), "vendors": [], "region": name})

    # Tags: britain.<kind>, numbered when a trade has more than one.
    counts = {}
    for p in sorted(places, key=lambda p: (p["kind"], p["y"], p["x"])):
        counts[p["kind"]] = counts.get(p["kind"], 0) + 1
    seen = {}
    for p in sorted(places, key=lambda p: (p["kind"], p["y"], p["x"])):
        seen[p["kind"]] = seen.get(p["kind"], 0) + 1
        p["tag"] = "britain." + p["kind"] + ("_%d" % seen[p["kind"]] if counts[p["kind"]] > 1 else "")
        p["spoken"] = SPOKEN[p["kind"]]

    # Spoken names from the shop signs: each sign goes to one place at most, the closest pairs first,
    # so a shop next door doesn't take its neighbour's name. A place with no sign near keeps its trade.
    pairs = sorted((math.hypot(s[0] - p["x"], s[1] - p["y"]), i, j)
                   for i, p in enumerate(places) if p["kind"] not in ("field", "graveyard")
                   for j, s in enumerate(signs))
    named, used = set(), set()
    for d, i, j in pairs:
        if d > SIGN_TILES or i in named or j in used:
            continue
        named.add(i)
        used.add(j)
        text = signs[j][2]
        places[i]["sign"] = text
        places[i]["spoken"] = text if re.match(r"(?i)(the|a|an) ", text) else "the " + text

    places.sort(key=lambda p: p["tag"])
    out = os.path.join(GTUO, "config", "places", "britain.json")
    os.makedirs(os.path.dirname(out), exist_ok=True)
    with open(out, "w", encoding="utf-8", newline="\n") as f:
        json.dump([{k: p[k] for k in ("tag", "kind", "spoken", "x", "y", "z", "vendors", "sign", "region") if k in p}
                   for p in places], f, indent=2, ensure_ascii=False)
        f.write("\n")

    write_vocabulary(places)
    write_grammar(places)
    print("%d places in Britain -> %s" % (len(places), out))
    for p in places:
        print("  %-26s %-24s %4d %4d  %s" % (p["tag"], p["spoken"][:24], p["x"], p["y"], ", ".join(p["vendors"])[:60]))


def write_vocabulary(places):
    path = os.path.join(GTUO, "llama", "prompts", "vocabulary.md")
    text = open(path, encoding="utf-8").read()
    table = "| Tag | Said as |\n|---|---|\n" + "".join("| %s | %s |\n" % (p["tag"], p["spoken"]) for p in places)
    new = re.sub(r"\| Tag \| Said as \|\n\|---\|---\|\n(\|.*\|\n)+", lambda m: table, text, count=1)
    with open(path, "w", encoding="utf-8", newline="\n") as f:
        f.write(new)


def write_grammar(places):
    path = os.path.join(GTUO, "llama", "prompts", "talk.gbnf")
    text = open(path, encoding="utf-8").read()
    rule = "place  ::= ( " + "\n           | ".join(" | ".join('"%s"' % p["tag"] for p in places[i:i + 4])
                                                for i in range(0, len(places), 4)) + " )\n"
    new = re.sub(r"place  ::= \((?:.|\n)*?\)\n", lambda m: rule, text, count=1)
    with open(path, "w", encoding="utf-8", newline="\n") as f:
        f.write(new)


if __name__ == "__main__":
    sys.exit(main())
