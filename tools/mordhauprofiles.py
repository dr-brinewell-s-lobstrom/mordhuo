"""Generate the server's default Mordhau attack table from the weapon sheet.

    python -I mordhauprofiles.py <weapons.csv> <out.cs>

Reads the Swing and Stab tables of ref/mordhau-weapons-*.csv (MORDHUO.md §8.6) and writes a C#
file of defaults for Server.Mordhuo.Combat: one profile per Mordhau weapon (strike = swing
figures, stab = stab figures, overhead = swing figures until tuned otherwise), plus the UO weapon
to Mordhau weapon mapping (the §8.6 draft). The server writes these into combat.json on first
run; tuning happens there.
"""

import csv
import sys

# UO weapon class -> Mordhau weapon (MORDHUO.md §8.6 draft; picks made where it offered two).
WEAPON_MAP = {
    "Dagger": "Dagger", "ButcherKnife": "Dagger", "SkinningKnife": "Dagger",
    "Cleaver": "Cleaver",
    "Broadsword": "Bastard Sword", "Katana": "Bastard Sword",
    "Longsword": "Longsword", "ThinLongsword": "Longsword",
    "VikingSword": "Arming Sword",
    "Cutlass": "Falchion", "Scimitar": "Messer",
    "Kryss": "Rapier",
    "ShortSpear": "Short Spear", "WarFork": "Short Spear",
    "Spear": "Spear", "Pitchfork": "Spear",
    "Axe": "Heavy Handaxe", "Hatchet": "Axe",
    "WarAxe": "War Axe",
    "BattleAxe": "Battle Axe", "DoubleAxe": "Battle Axe", "TwoHandedAxe": "Battle Axe",
    "LargeBattleAxe": "Pole Axe",
    "ExecutionersAxe": "Exec Sword",
    "Pickaxe": "Heavy Handaxe",
    "Club": "Mace", "Mace": "Mace",
    "WarMace": "Eveningstar",
    "HammerPick": "Warhammer",
    "WarHammer": "Maul", "Maul": "Maul",
    "QuarterStaff": "Quarter Staff", "GnarledStaff": "Quarter Staff", "BlackStaff": "Quarter Staff",
    "ShepherdsCrook": "Quarter Staff",
    "Bardiche": "Bardiche",
    "Halberd": "Halberd",
    "Fists": "Fists",
    # Not pre-T2A (Age of Shadows): the Captain's exception, for couching (2026-10-13). Mordhau's lance
    # isn't in the sheet; the spear's timings and length stand in.
    "Lance": "Spear",
}

# HitStaminaReward from each weapon blueprint (stamina refunded by a hit). BP_MordhauWeapon's
# default is 10; these weapons override it to 5 on at least one attack (one value per weapon here).
HIT_REWARD_5 = {"Dagger", "Short Sword", "Cleaver", "Quarter Staff", "Training Sword", "Axe", "Rapier",
                "Short Spear", "War Axe", "Battle Axe"}

# bStopOnHit from each weapon blueprint's primary StrikeAttack / StabAttack (the overhead follows the
# strike): blunt weapons stop on what they hit, blades slice on through. Alternate grips (Second*
# attacks, e.g. half-swording) aren't modelled.
STOP_ON_HIT = {"Eveningstar": (True, False), "Axe": (False, True), "Battle Axe": (False, True),
               "Mace": (True, True), "Maul": (True, False), "Quarter Staff": (True, True),
               "War Axe": (False, True), "Warhammer": (True, True)}

# TurnCaps (yaw, degrees a second) from each weapon blueprint's primary StrikeAttack / StabAttack
# (the overhead follows the strike): how fast an attack can turn while it winds up (MORDHUO.md 4.16).
# Blueprints: Heavy Handaxe = BP_HandAxe, Eveningstar = BP_2Hmace, Training Sword = BP_Federschwert,
# Exec Sword = BP_ExecutionerSword, Pole Axe = BP_Poleaxe, Cleaver = BP_MeatCleaver.
TURN_CAPS = {
    "Dagger": (325, 325), "Short Sword": (325, 325), "Cleaver": (300, 300), "Quarter Staff": (325, 325),
    "Training Sword": (300, 300), "Arming Sword": (325, 325), "Axe": (287.5, 312.5),
    "Warhammer": (287.5, 312.5), "Falchion": (287.5, 312.5), "Heavy Handaxe": (262.5, 287.5),
    "Mace": (275, 300), "Rapier": (325, 325), "Short Spear": (262.5, 275), "Bastard Sword": (287.5, 325),
    "Messer": (250, 275), "Billhook": (245, 270), "Longsword": (253.75, 285), "War Axe": (262.5, 312.5),
    "Estoc": (275, 270), "Battle Axe": (245, 300), "Pole Axe": (250, 300), "Exec Sword": (240, 262.5),
    "Greatsword": (245, 270), "Maul": (255, 262.5), "Bardiche": (245, 275), "Eveningstar": (237.5, 270),
    "Spear": (237.5, 240), "Zweihander": (240, 262.5), "Halberd": (245, 262.5), "Fists": (325, 325),
}

# Bare hands: not in the sheet. From Mordhau's BP_FistsWeapon (StrikeAttack, StabAttack: windup,
# release, ComboWindupIncrease 0.175, MissStaminaCost 9 / 5); recovery 700 as every sheet weapon.
# Length, drain and negation aren't overridden there: guesses to tune.
FISTS_STRIKE = {"windup": 475, "combo": 650, "release": 450, "recovery": 700, "length": 35, "miss": 9,
                "drain": 10, "negation": 4}
FISTS_STAB = {"windup": 450, "combo": 625, "release": 325, "recovery": 700, "length": 35, "miss": 5,
              "drain": 10, "negation": 4}


def ms(text):
    return int(text.strip().removesuffix("ms").strip())


def read_table(rows, header_index):
    table = {}

    for row in rows[header_index + 1:]:
        if not row or not row[0].strip():
            break

        name = row[0].strip().replace("ä", "a")  # Zweihänder: keep config keys ASCII
        # 12 damage columns (head/chest/legs x 4 armor tiers) come before the timings.
        t = row[13:23]
        table[name] = {"windup": ms(t[0]), "combo": ms(t[1]), "release": ms(t[2]), "recovery": ms(t[3]),
                       "length": int(t[4].strip().removesuffix("cm")), "miss": int(t[5]),
                       "drain": int(t[8]), "negation": int(t[9])}

    return table


def attack(a, reward, turn_cap, stop=False):
    return (f"new AttackTiming {{ WindupMs = {a['windup']}, ComboMs = {a['combo']}, ReleaseMs = {a['release']}, "
            f"RecoveryMs = {a['recovery']}, LengthCm = {a['length']}, StaminaCost = {a['miss']}, "
            f"HitStaminaReward = {reward}, StaminaDrain = {a['drain']}, DrainNegation = {a['negation']}, "
            f"TurnCapDegreesPerSecond = {turn_cap:g}"
            + (", StopOnHit = true" if stop else "") + " }")


def main():
    if len(sys.argv) != 3:
        print(__doc__)
        return 2

    with open(sys.argv[1], encoding="utf-8", newline="") as f:
        rows = list(csv.reader(f))

    # Two tables, Swing then Stab, each under its own "Weapon" header row, same column layout.
    headers = [i for i, r in enumerate(rows) if r and r[0].strip() == "Weapon"]
    swing = read_table(rows, headers[0])
    stab = read_table(rows, headers[1])

    swing["Fists"] = FISTS_STRIKE
    stab["Fists"] = FISTS_STAB

    missing = sorted(set(WEAPON_MAP.values()) - set(swing))
    if missing:
        print("unknown Mordhau weapons in WEAPON_MAP:", missing)
        return 1

    missing = sorted(set(swing) - set(TURN_CAPS))
    if missing:
        print("no TURN_CAPS for:", missing)
        return 1

    out = []
    out.append("// Generated by tools/mordhauprofiles.py from ref/mordhau-weapons-2026-10-10.csv (MORDHUO.md §8.6).")
    out.append("// Regenerate rather than edit: these are first-run defaults; tuning happens in combat.json.")
    out.append("")
    out.append("using System.Collections.Generic;")
    out.append("")
    out.append("namespace Server.Mordhuo.Combat;")
    out.append("")
    out.append("public static class MordhauDefaults")
    out.append("{")
    out.append("    public static Dictionary<string, WeaponProfile> Profiles() =>")
    out.append("        new()")
    out.append("        {")

    for name in swing:
        reward = 5 if name in HIT_REWARD_5 else 10
        stop_strike, stop_stab = STOP_ON_HIT.get(name, (False, False))
        cap_strike, cap_stab = TURN_CAPS[name]
        out.append(f"            [\"{name}\"] = new WeaponProfile")
        out.append("            {")
        out.append(f"                Strike = {attack(swing[name], reward, cap_strike, stop_strike)},")
        out.append(f"                Stab = {attack(stab[name], reward, cap_stab, stop_stab)},")
        out.append(f"                Overhead = {attack(swing[name], reward, cap_strike, stop_strike)}")
        out.append("            },")

    out.append("        };")
    out.append("")
    out.append("    public static Dictionary<string, string> Weapons() =>")
    out.append("        new()")
    out.append("        {")

    for uo, mordhau in WEAPON_MAP.items():
        out.append(f"            [\"{uo}\"] = \"{mordhau}\",")

    out.append("        };")
    out.append("}")
    out.append("")

    with open(sys.argv[2], "w", encoding="utf-8", newline="\n") as f:
        f.write("\n".join(out))

    print(f"{len(swing)} profiles, {len(WEAPON_MAP)} weapons -> {sys.argv[2]}")
    return 0


if __name__ == "__main__":
    sys.exit(main())
