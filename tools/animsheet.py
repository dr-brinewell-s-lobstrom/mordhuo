"""Sprite sheets of player animations, from the classic anim.mul / anim.idx and tiledata.mul.

    python -I animsheet.py <uodata> <out_dir> [--scale N]      (default scale 2)

Writes into out_dir, which should hold nothing but these sheets:

  poses-body<400|401>-dir<0-4>.png   every animation group of the male / female body, one sheet
                                     per stored direction, a row per group, every frame across
  attack-<nn>-<weapon>.png           one swing group, drawn with a weapon that uses it natively,
                                     a row per direction
  swings-<weapon>.png                one weapon drawn through all six melee swing groups, from the
                                     side and from a 3/4 view, to judge borrowed swings (a stab for
                                     a sword, an overhead for an axe; MORDHUO.md §8.9). swings-fists:
                                     bare hands through the swings and the wrestling punch, to pick
                                     the three punches

Every layer of a frame is drawn on the same anchor, as the client does, so poses line up. The
weapon is drawn over the body; the client does the same. Stored direction 0 faces the viewer;
the client mirrors 1-3 for the right-hand facings. Reads only.
"""

import os
import struct
import sys

from PIL import Image, ImageDraw, ImageFont

PEOPLE_GROUPS = [
    "WalkUnarmed", "WalkArmed", "RunUnarmed", "RunArmed", "Stand", "Fidget1", "Fidget2",
    "StandOnehandedAttack", "StandTwohandedAttack", "AttackOnehanded", "AttackUnarmed1",
    "AttackUnarmed2", "AttackTwohandedDown", "AttackTwohandedWide", "AttackTwohandedJab",
    "WalkWarmode", "CastDirected", "CastArea", "AttackBow", "AttackCrossbow", "GetHit", "Die1",
    "Die2", "OnmountRideSlow", "OnmountRideFast", "OnmountStand", "OnmountAttack",
    "OnmountAttackBow", "OnmountAttackCrossbow", "OnmountSlapHorse", "Turn",
    "AttackUnarmedAndWalk", "EmoteBow", "EmoteSalute", "Fidget3",
]

# ModernUO's WeaponAnimation for the groups weapons play; ClassicUO's names for 10 and 11 mislead.
WEAPON_ANIMATION = {9: "Slash1H", 10: "Pierce1H", 11: "Bash1H", 12: "Bash2H", 13: "Slash2H",
                    14: "Pierce2H", 18: "ShootBow", 19: "ShootXBow", 31: "Wrestle"}

# Swing group -> a pre-T2A weapon whose ModernUO DefAnimation is that group.
ATTACK_WEAPONS = [
    (9, "katana", 0x13FF),
    (10, "kryss", 0x1401),
    (11, "mace", 0x0F5C),
    (12, "quarterstaff", 0x0E89),
    (13, "halberd", 0x143E),
    (14, "spear", 0x0F62),
    (18, "bow", 0x13B2),
    (19, "crossbow", 0x0F50),
    (31, "wrestling", None),
]

MELEE_SWINGS = [9, 10, 11, 12, 13, 14]

# One weapon of each kind, for the borrowed-swing sheets: (name, item, native group).
SWING_WEAPONS = [
    ("katana", 0x13FF, 9), ("broadsword", 0x0F5E, 9), ("kryss", 0x1401, 10), ("mace", 0x0F5C, 11),
    ("warhammer", 0x1439, 12), ("quarterstaff", 0x0E89, 12), ("battleaxe", 0x0F47, 13),
    ("halberd", 0x143E, 13), ("spear", 0x0F62, 14),
    ("fists", None, 31),
]
SWING_DIRECTIONS = [2, 1]

# Stored direction -> how it faces on screen (ClassicUO Animation.GetAnimDirection).
DIRECTION_NAMES = ["0: faces the viewer (screen down)", "1: faces screen down-left (mirrored: down-right)",
                   "2: faces screen left (mirrored: right)", "3: faces screen up-left (mirrored: up-right)",
                   "4: faces away (screen up)"]
DIRECTION_SHORT = ["dir 0 (toward)", "dir 1 (down-left)", "dir 2 (left)", "dir 3 (up-left)", "dir 4 (away)"]

LABEL_W = 230
CELL_W = 110
CELL_H = 120
HEADER_H = 40
ANCHOR = (CELL_W // 2, CELL_H - 18)
BACKGROUND = (96, 104, 96)

TILEDATA_LAND_BLOCK = 4 + 32 * 30   # 7.0.9+ layout: 64-bit flags
TILEDATA_ITEM_BLOCK = 4 + 32 * 41


def index_base(body):
    """First anim.idx entry of a body or equipment animation: 110 high, 65 low, 175 people."""
    if body < 200:
        return body * 110, 22
    if body < 400:
        return 22000 + (body - 200) * 65, 13
    return 35000 + (body - 400) * 175, 35


def item_anim_id(tiledata, item_id):
    """The equipment animation of an item (tiledata AnimID), 7.0.9+ tiledata layout."""
    pos = 512 * TILEDATA_LAND_BLOCK + (item_id // 32) * TILEDATA_ITEM_BLOCK + 4 + (item_id % 32) * 41
    tiledata.seek(pos + 14)
    return struct.unpack("<H", tiledata.read(2))[0]


class Anims:
    def __init__(self, uodata):
        self._mul = open(os.path.join(uodata, "anim.mul"), "rb")
        self._idx = open(os.path.join(uodata, "anim.idx"), "rb")
        self._cache = {}

    def frames(self, body, group, direction):
        """[(image, centerX, centerY) or None, ...] for one group and stored direction."""
        key = (body, group, direction)

        if key not in self._cache:
            base, groups = index_base(body)
            self._cache[key] = self._read(base + group * 5 + direction) if group < groups else []

        return self._cache[key]

    def group_count(self, body):
        return index_base(body)[1]

    def _read(self, entry):
        self._idx.seek(entry * 12)
        lookup, length, _extra = struct.unpack("<iii", self._idx.read(12))

        if lookup < 0 or length <= 0:
            return []

        self._mul.seek(lookup)
        data = self._mul.read(length)
        palette = []

        for i in range(256):
            c = struct.unpack_from("<H", data, i * 2)[0]
            palette.append((((c >> 10) & 31) * 255 // 31, ((c >> 5) & 31) * 255 // 31, (c & 31) * 255 // 31, 255))

        base = 512
        count = struct.unpack_from("<i", data, base)[0]
        offsets = struct.unpack_from("<%di" % count, data, base + 4)
        frames = []

        for off in offsets:
            p = base + off
            cx, cy, w, h = struct.unpack_from("<hhHH", data, p)
            p += 8

            if w == 0 or h == 0:
                frames.append(None)
                continue

            img = Image.new("RGBA", (w, h), (0, 0, 0, 0))
            px = img.load()
            x_base = cx - 0x200
            y_base = cy + h - 0x200

            while True:
                header = struct.unpack_from("<I", data, p)[0]
                p += 4

                if header == 0x7FFF7FFF:
                    break

                header ^= (0x200 << 22) | (0x200 << 12)
                x = ((header >> 22) & 0x3FF) + x_base
                y = ((header >> 12) & 0x3FF) + y_base
                run = header & 0xFFF

                for i in range(run):
                    if 0 <= x + i < w and 0 <= y < h:
                        px[x + i, y] = palette[data[p + i]]

                p += run

            frames.append((img, cx, cy))

        return frames


class Sheet:
    """A grid of labelled rows of frames; each frame is a stack of layers on one anchor."""

    def __init__(self, title, rows, columns):
        self.width = LABEL_W + CELL_W * max(1, columns)
        self.height = HEADER_H + CELL_H * rows
        self.image = Image.new("RGBA", (self.width, self.height), BACKGROUND + (255,))
        self.draw = ImageDraw.Draw(self.image)
        self.font = ImageFont.load_default(size=14)
        self.small = ImageFont.load_default(size=11)
        self.draw.text((8, 10), title, fill="white", font=self.font)

    def row(self, r, label, sublabel, layer_rows):
        """layer_rows: per layer, that layer's frame list. The body comes first."""
        top = HEADER_H + r * CELL_H
        self.draw.line([(0, top), (self.width, top)], fill=(70, 76, 70))
        self.draw.text((8, top + CELL_H // 2 - 16), label, fill="white", font=self.font)
        self.draw.text((8, top + CELL_H // 2 + 4), sublabel, fill=(210, 210, 210), font=self.small)

        for f in range(len(layer_rows[0])):
            left = LABEL_W + f * CELL_W
            self.draw.text((left + 4, top + 3), str(f), fill=(230, 230, 160), font=self.small)
            ax, ay = left + ANCHOR[0], top + ANCHOR[1]

            for frames in layer_rows:
                if f < len(frames) and frames[f] is not None:
                    img, cx, cy = frames[f]
                    self.image.alpha_composite(img, (ax - cx, ay - cy - img.height))

    def save(self, path, scale):
        img = self.image

        if scale != 1:
            img = img.resize((self.width * scale, self.height * scale), Image.NEAREST)

        img.convert("RGB").save(path)
        print(path, img.size)


def group_label(g):
    name = PEOPLE_GROUPS[g]
    return f"{g:2d} {name}" + (f" = {WEAPON_ANIMATION[g]}" if g in WEAPON_ANIMATION else "")


def poses(anims, out_dir, scale, body):
    groups = anims.group_count(body)

    for direction in range(5):
        rows = [anims.frames(body, g, direction) for g in range(groups)]
        sheet = Sheet(f"body {body}   direction {DIRECTION_NAMES[direction]}   (frame numbers from 0)",
                      groups, max(len(r) for r in rows))

        for g, frames in enumerate(rows):
            sheet.row(g, group_label(g), f"{len(frames)} frames", [frames])

        sheet.save(os.path.join(out_dir, f"poses-body{body}-dir{direction}.png"), scale)


def attacks(anims, tiledata, out_dir, scale, body):
    for group, weapon, item_id in ATTACK_WEAPONS:
        anim = item_anim_id(tiledata, item_id) if item_id else None
        rows = [anims.frames(body, group, d) for d in range(5)]
        what = f"{weapon} (item 0x{item_id:04X}, animation {anim})" if item_id else "no weapon"
        sheet = Sheet(f"group {group_label(group).strip()}   body {body}   {what}", 5, max(len(r) for r in rows))

        for d in range(5):
            layers = [rows[d]] + ([anims.frames(anim, group, d)] if anim else [])
            sheet.row(d, DIRECTION_SHORT[d], f"{len(rows[d])} frames", layers)

        sheet.save(os.path.join(out_dir, f"attack-{group:02d}-{weapon}.png"), scale)

    for weapon, item_id, native in SWING_WEAPONS:
        anim = item_anim_id(tiledata, item_id) if item_id else None
        groups = MELEE_SWINGS + ([native] if native not in MELEE_SWINGS else [])
        what = f"item 0x{item_id:04X}" if item_id else "bare hands"
        sheet = Sheet(f"{weapon} ({what}) through every melee swing   native: {native} {WEAPON_ANIMATION.get(native, PEOPLE_GROUPS[native])}",
                      len(groups) * len(SWING_DIRECTIONS), 7)
        r = 0

        for group in groups:
            for d in SWING_DIRECTIONS:
                label = f"{group:2d} {WEAPON_ANIMATION.get(group, PEOPLE_GROUPS[group])}" + ("  (native)" if group == native else "")
                layers = [anims.frames(body, group, d)] + ([anims.frames(anim, group, d)] if anim else [])
                sheet.row(r, label, DIRECTION_SHORT[d], layers)
                r += 1

        sheet.save(os.path.join(out_dir, f"swings-{weapon}.png"), scale)


def main():
    if len(sys.argv) < 3:
        print(__doc__)
        return 2

    uodata, out_dir = sys.argv[1], sys.argv[2]
    args = sys.argv[3:]
    scale = int(args[1]) if args[:1] == ["--scale"] else 2
    os.makedirs(out_dir, exist_ok=True)
    anims = Anims(uodata)

    for body in (400, 401):
        poses(anims, out_dir, scale, body)

    with open(os.path.join(uodata, "tiledata.mul"), "rb") as tiledata:
        attacks(anims, tiledata, out_dir, scale, 400)

    return 0


if __name__ == "__main__":
    sys.exit(main())
