"""Markdown table of every pre-T2A UO weapon, its Mordhau profile and the timings the server uses.

    python -I weapontable.py <uodata> <combat.json>

Reads the live combat.json (so the table shows tuned values, not just defaults) and each
weapon's hand count from tiledata.mul (the equipment layer: 1 one-handed, 2 two-handed), or
from ModernUO's code where it overrides tiledata.
Prints markdown for MORDHUO.md. Reads only.
"""

import json
import os
import struct
import sys

# Pre-T2A weapons in arena order: (ModernUO class, item ID).
WEAPONS = [
    ("Dagger", 0x0F52), ("ButcherKnife", 0x13F6), ("SkinningKnife", 0x0EC4), ("Cleaver", 0x0EC3),
    ("Broadsword", 0x0F5E), ("Katana", 0x13FF), ("Longsword", 0x0F61), ("ThinLongsword", 0x13B8),
    ("VikingSword", 0x13B9), ("Cutlass", 0x1441), ("Scimitar", 0x13B6), ("Kryss", 0x1401),
    ("ShortSpear", 0x1403), ("WarFork", 0x1405), ("Spear", 0x0F62), ("Pitchfork", 0x0E87),
    ("Axe", 0x0F49), ("Hatchet", 0x0F43), ("WarAxe", 0x13B0), ("BattleAxe", 0x0F47),
    ("DoubleAxe", 0x0F4B), ("TwoHandedAxe", 0x1443), ("LargeBattleAxe", 0x13FB),
    ("ExecutionersAxe", 0x0F45), ("Pickaxe", 0x0E86), ("Club", 0x13B4), ("Mace", 0x0F5C),
    ("WarMace", 0x1407), ("HammerPick", 0x143D), ("WarHammer", 0x1439), ("Maul", 0x143B),
    ("QuarterStaff", 0x0E89), ("GnarledStaff", 0x13F8), ("BlackStaff", 0x0DF0),
    ("ShepherdsCrook", 0x0E81), ("Bardiche", 0x0F4D), ("Halberd", 0x143E), ("Fists", None),
    ("Bow", 0x13B2), ("Crossbow", 0x0F50), ("HeavyCrossbow", 0x13FD),
]

# ModernUO sets these layers in code, overriding tiledata; the runtime layer picks 1H or 2H swings.
CODE_LAYER = {"BattleAxe": "2H", "WarHammer": "2H", "HammerPick": "1H", "Bow": "2H", "Crossbow": "2H",
              "HeavyCrossbow": "2H"}

LAND_BLOCK = 4 + 32 * 30
ITEM_BLOCK = 4 + 32 * 41


def hands(tiledata, cls, item_id):
    if cls in CODE_LAYER:
        return CODE_LAYER[cls]

    if item_id is None:
        return "—"

    tiledata.seek(512 * LAND_BLOCK + (item_id // 32) * ITEM_BLOCK + 4 + (item_id % 32) * 41 + 9)
    layer = struct.unpack("<B", tiledata.read(1))[0]
    return {1: "1H", 2: "2H"}.get(layer, f"layer {layer}")


def spaced(name):
    out = ""

    for i, c in enumerate(name):
        if c.isupper() and i and not name[i - 1].isupper():
            out += " "
        out += c

    return out


def row(cells):
    return "| " + " | ".join(str(c) for c in cells) + " |"


def main():
    if len(sys.argv) != 3:
        print(__doc__)
        return 2

    sys.stdout.reconfigure(encoding="utf-8", newline="\n")

    with open(sys.argv[2], encoding="utf-8") as f:
        config = json.load(f)

    tile = config["TileCm"]
    arm = config["ArmReachCm"]
    body = config["BodyRadiusCm"]
    profiles = config["Profiles"]
    mapping = config["Weapons"]

    header = ["UO weapon", "Hands", "Mordhau weapon", "Length (cm)", "Reach (tiles)",
              "Strike windup", "Strike release", "Strike recovery", "Strike combo",
              "Stab windup", "Stab release", "Stab recovery", "Stab combo",
              "Miss cost (strike / stab)", "Hit refund", "Parry drain", "Drain negation"]

    lines = [row(header), row(["---"] * len(header))]
    used = set()

    with open(os.path.join(sys.argv[1], "tiledata.mul"), "rb") as tiledata:
        for cls, item in WEAPONS:
            mordhau = mapping.get(cls)
            p = profiles.get(mordhau) if mordhau else None

            if p is None:
                lines.append(row([spaced(cls), hands(tiledata, cls, item), "— (ranged; classic combat)"] + [""] * (len(header) - 3)))
                continue

            used.add(mordhau)
            st, sb = p["Strike"], p["Stab"]
            reach = (arm + st["LengthCm"] + body) / tile
            lines.append(row([
                spaced(cls), hands(tiledata, cls, item), mordhau, st["LengthCm"], f"{reach:.2f}",
                st["WindupMs"], st["ReleaseMs"], st["RecoveryMs"], st["ComboMs"],
                sb["WindupMs"], sb["ReleaseMs"], sb["RecoveryMs"], sb["ComboMs"],
                f"{st['StaminaCost']} / {sb['StaminaCost']}", st.get("HitStaminaReward", 10), st["StaminaDrain"],
                st["DrainNegation"],
            ]))

    print("\n".join(lines))
    print()

    unused = [name for name in profiles if name not in used]

    if unused:
        uh = ["Unused Mordhau weapon", "Length (cm)", "Strike windup", "Strike release", "Strike recovery",
              "Stab windup", "Stab release", "Stab recovery"]
        print(row(uh))
        print(row(["---"] * len(uh)))

        for name in unused:
            st, sb = profiles[name]["Strike"], profiles[name]["Stab"]
            print(row([name, st["LengthCm"], st["WindupMs"], st["ReleaseMs"], st["RecoveryMs"],
                       sb["WindupMs"], sb["ReleaseMs"], sb["RecoveryMs"]]))

    return 0


if __name__ == "__main__":
    sys.exit(main())
