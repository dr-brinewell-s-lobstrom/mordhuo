"""MORDHUO monitoring panel: live combat and movement state from the server's local feed.

    python -I combatpanel.py [server_port] [client_port]     (defaults 2594 and 2595)

Connects to 127.0.0.1 only and reconnects by itself: to the server's feed (TelemetryPort in
combat.json) and to the client's input feed. Four views:
  - input: the MORDHUO keys and mouse buttons lit as they're pressed, wheel notches flashing, and
    a flash of what the input produced (strike, stab, parry, feint...) from the server's events
  - per combatant: stamina, hits, phase and frame, and a timeline of the current (or last)
    activity, with windup, charge, release and recovery drawn to scale, the release's frame
    boundaries, the reach share of every release tick, and hit / parry / miss markers at the
    moment they happened
  - overhead: bodies as circles in the game's own orientation, facing, aim, the reach wedge of a
    release in progress, and a couch's damage cone on the mount's heading (shaded by damage share;
    labelled centre / edge damage before armor against a player, and the speed as a share of full
    gallop)
  - event log: every event, with timings in milliseconds
"""

import json
import math
import queue
import socket
import sys
import threading
import time
import tkinter as tk

TICK_MS = 1000 / 30
BODY_RADIUS = 0.36  # tiles, movement.json BodyRadius
COLOURS = {"Windup": "#4a7bd0", "Charge": "#9a4ad0", "Release": "#d04a4a", "Recovery": "#808080",
           "Feint": "#d0a04a", "Parry": "#3fbf6f", "ParryRecovery": "#2f6f4f", "Parried": "#7fff9f",
           "Flinch": "#e0e040", "ShieldRaise": "#5f9fdf", "ShieldHeld": "#2f6fbf", "ShieldRecovery": "#3f5f7f",
           "ThrowWindup": "#c08040", "Draw": "#c0a060", "DrawHeld": "#e0c080", "Stunned": "#ff40ff",
           "Fumble": "#ff8040"}
EVENT_MARK = {"hit": "#ffffff", "parry": "#7fff9f", "miss": "#ff9f3f", "trade": "#ff40ff",
              "guardbreak": "#ff4040", "chamber": "#ffd040", "morph": "#40d0ff", "clash": "#c0c0ff",
              "block": "#5f9fdf", "wall": "#a08060", "disarm": "#ff4040", "stun": "#ff40ff"}
DIR_VECTORS = [(0, -1), (1, -1), (1, 0), (1, 1), (0, 1), (-1, 1), (-1, 0), (-1, -1)]


def reader(port, label, out):
    """Background thread: read JSON lines into the queue, reconnecting forever."""
    while True:
        try:
            with socket.create_connection(("127.0.0.1", port), timeout=3) as s:
                s.settimeout(None)
                out.put({"k": "_status", "src": label, "text": f"{label}: connected (127.0.0.1:{port})"})
                buf = b""

                while True:
                    chunk = s.recv(65536)

                    if not chunk:
                        break

                    buf += chunk

                    while b"\n" in buf:
                        line, buf = buf.split(b"\n", 1)

                        if line:
                            out.put(json.loads(line))
        except (OSError, ValueError) as e:
            out.put({"k": "_status", "src": label, "text": f"{label}: not connected ({e.__class__.__name__}); retrying"})

        time.sleep(2)


class Activity:
    """One combatant's current or last activity: phase segments, release reach samples, events."""

    def __init__(self, tick):
        self.start = tick
        self.segments = []      # [phase, start_tick, end_tick or None]
        self.shares = []        # (tick, share) during release
        self.events = []        # (tick, kind)
        self.frames = None      # (first, last, release_ms) of the release

    def end_tick(self, now):
        last = self.segments[-1] if self.segments else None
        return now if last is None or last[2] is None else last[2]


class Panel:
    def __init__(self, root, port, client_port):
        self.root = root
        self.q = queue.Queue()
        self.states = {}        # id -> latest state line
        self.seen = {}          # id -> last tick seen
        self.activities = {}    # id -> Activity
        self.tick = 0
        self.statuses = {}
        self.inputs = {}
        self.wheel_flash = {"up": 0.0, "down": 0.0}
        self.action_flash = []  # (until, text, colour)
        self.flights = {}       # id -> latest flight line (thrown or dropped items in the air)
        root.title("MORDHUO monitor")
        root.configure(bg="#202020")

        self.status = tk.Label(root, text="starting", fg="#a0a0a0", bg="#202020", anchor="w")
        self.status.pack(fill="x")
        self.keys = tk.Canvas(root, width=1180, height=96, bg="#1a1a1a", highlightthickness=0)
        self.keys.pack(fill="x")

        top = tk.Frame(root, bg="#202020")
        top.pack(fill="both", expand=True)
        self.rows = tk.Canvas(top, width=760, height=420, bg="#181818", highlightthickness=0)
        self.rows.pack(side="left", fill="both", expand=True)
        self.map = tk.Canvas(top, width=420, height=420, bg="#141414", highlightthickness=0)
        self.map.pack(side="right")

        self.log = tk.Text(root, height=14, bg="#101010", fg="#d0d0d0", font=("Consolas", 9))
        self.log.pack(fill="both", expand=True)

        threading.Thread(target=reader, args=(port, "server", self.q), daemon=True).start()
        threading.Thread(target=reader, args=(client_port, "client", self.q), daemon=True).start()
        self.root.after(33, self.update)

    # ------------------------------------------------------------- feed

    def update(self):
        try:
            while True:
                self.handle(self.q.get_nowait())
        except queue.Empty:
            pass

        self.draw_keys()
        self.draw_rows()
        self.draw_map()
        self.root.after(33, self.update)

    def handle(self, e):
        kind = e.get("k")

        if kind == "_status":
            self.statuses[e["src"]] = e["text"]
            self.status.config(text="     ".join(self.statuses[k] for k in sorted(self.statuses)))
            return

        if kind == "in":
            self.inputs = e
            now = time.time()
            if e.get("wheelUp"):
                self.wheel_flash["up"] = now + 0.25
            if e.get("wheelDown"):
                self.wheel_flash["down"] = now + 0.25
            return

        self.tick = max(self.tick, e.get("t", 0))

        if kind == "s":
            self.on_state(e)
        elif kind == "p":
            self.flights[e["id"]] = e
        else:
            if kind == "land":
                self.flights.pop(e.get("id"), None)
            self.on_event(e)

    def on_state(self, e):
        who = e["a"]
        self.states[who] = e
        self.seen[who] = e["t"]
        phase = e.get("phase")
        act = self.activities.get(who)

        if phase is None:
            if act and act.segments and act.segments[-1][2] is None:
                act.segments[-1][2] = e["t"]
            return

        if act is None or (act.segments and act.segments[-1][2] is not None):
            act = Activity(e["t"])
            self.activities[who] = act

        if not act.segments or act.segments[-1][0] != phase:
            if act.segments:
                act.segments[-1][2] = e["t"]
            act.segments.append([phase, e["t"], None])

        if phase == "Release":
            act.shares.append((e["t"], e.get("share", 0)))
            act.frames = (e.get("windupEnd", 0) + 1, e.get("releaseEnd", 0), e.get("release", 0))

    def on_event(self, e):
        kind = e["k"]
        actor = e.get("a")

        # A new attack, parry or flinch starts a fresh timeline for its actor.
        starter = actor if kind in ("attack", "parryup", "throwstart", "shieldup", "draw") else e.get("a") if kind == "flinch" else None

        if starter is not None:
            self.activities[starter] = Activity(e["t"])

        for who in (actor, e.get("b")):
            if who in self.activities and kind in EVENT_MARK:
                self.activities[who].events.append((e["t"], kind))

        # What the local player's input produced (the realtime player: the one with velocity data).
        me = next((w for w, s in self.states.items() if "vx" in s), None)
        flash = {"attack": (lambda: e["type"].upper() + (" RIPOSTE" if e.get("riposte") else "")
                            + (" COMBO" if e.get("combo") else ""), "#d04a4a"),
                 "parryup": (lambda: "PARRY", "#3fbf6f"), "feint": (lambda: "FEINT", "#d0a04a"),
                 "morph": (lambda: "MORPH > " + e["to"].upper(), "#40d0ff"),
                 "shieldup": (lambda: "FIST BLOCK" if e.get("fist") else "BLOCK UP", "#5f9fdf"),
                 "shielddown": (lambda: "BLOCK DOWN", "#3f5f7f"),
                 "wall": (lambda: "STRUCK WALL", "#a08060"),
                 "jump": (lambda: "JUMP", "#40d0ff"),
                 "disarm": (lambda: "DISARMED", "#ff4040"), "stun": (lambda: "STUN", "#ff40ff"),
                 "throwstart": (lambda: "THROW", "#c08040"), "drop": (lambda: "DROP", "#a0a0a0"),
                 "draw": (lambda: "DRAW", "#c0a060"), "shoot": (lambda: "LOOSE", "#e0c080"),
                 "fumble": (lambda: "EXHAUSTED" if e.get("exhausted") else "NOT READY", "#ff8040"),
                 "cast": (lambda: "CAST " + e["spell"].upper(), "#a060ff"),
                 "castfeint": (lambda: f"BREAK OFF ({e['pct']}%)", "#d0a04a")}

        if actor == me and kind in flash:
            text, colour = flash[kind]
            self.action_flash.append((time.time() + 0.6, text(), colour))

        self.write_log(e)

    def write_log(self, e):
        ms = e["t"] * TICK_MS
        a, b = e.get("an", ""), e.get("bn", "")
        k = e["k"]
        detail = {
            "attack": lambda: f"{a} {e['type'].upper()} ({e['weapon']}, group {e['group']}) windup {e['windup']} ms"
                              f"{' RIPOSTE' if e.get('riposte') else ''}{' COMBO' if e.get('combo') else ''}"
                              f", release {e['release']}, recovery {e['recovery']}",
            "release": lambda: f"{a} releases (x{e['bonus']} damage), {e['ms']} ms",
            "hit": lambda: f"{a} HIT {b}{' with a thrown ' + e['thrown'] if e.get('thrown') else ''}: "
                           f"{e['dmg']} dmg{' (absorbed by armor)' if e['dmg'] == 0 else ''}"
                           f"{' (glancing)' if e['glance'] else ''}, frame {e['frame']} "
                           f"reach {e['share']:.0%}, {e['relms']} ms into release, {e['dist']:.2f} tiles, {e['angle']:.0f}° off aim",
            "miss": lambda: f"{a} missed {b}: {e['reason']} ({e['dist']:.2f} tiles, reach {e['reach']:.2f}, {e['angle']:.0f}°)",
            "parry": lambda: f"{b} PARRIED {a}, frame {e['frame']}, {e['relms']} ms into release",
            "chamber": lambda: f"{b} CHAMBERED {a}, frame {e['frame']}, {e['relms']} ms into release",
            "clash": lambda: f"{a} and {b} CLASH: releases {e['relms']} and {e['otherms']} ms in",
            "morph": lambda: f"{a} morphs {e['from']} -> {e['to']} at {e['progress']:.0%} of windup, {e['remaining']} ms left",
            "guardbreak": lambda: f"{b}'s guard BROKEN by {a} (needed {e['drain']} stamina)",
            "flinch": lambda: f"{a} flinches from {b}: {e['ms']} ms, interrupted {e['interrupted']}",
            "trade": lambda: f"{a} hit by {b} mid-release: blows traded",
            "feint": lambda: f"{a} feints ({e['ms']} ms back to stance)",
            "parryup": lambda: f"{a} raises a parry",
            "parrymiss": lambda: f"{a}'s parry caught nothing (locked out)",
            "shieldup": lambda: f"{a} raises the fists (held while R is down; stops punches only)" if e.get("fist")
                                else f"{a} raises a held block (locks after the raise; R again lowers it)",
            "shielddown": lambda: f"{a} lowers the {'fists' if e.get('fist') else 'held block'}",
            "block": lambda: f"{b} BLOCKED {a} with {'fists' if e.get('fist') else 'a shield'}: bounced off, "
                             f"frame {e['frame']}, {e['relms']} ms into release",
            "wall": lambda: f"{a}'s blade struck an obstacle (frame {e['frame']}) and recoiled",
            "jump": lambda: f"{a} jumps",
            "disarm": lambda: f"{a} is DISARMED ({e['item']}): hit with no stamina",
            "stun": lambda: f"{a} STUNS {b} for {e['ms']} ms: a punch with no stamina left",
            "throwstart": lambda: f"{a} winds up a throw ({e['item']})",
            "throw": lambda: f"{a} throws {e['item']} ({e['weight']} st) at {e['speed']:.1f} tiles/s",
            "drop": lambda: f"{a} drops {e['item']}",
            "draw": lambda: f"{a} draws a {e['weapon']} ({e['ms']} ms to full draw)",
            "fumble": lambda: f"{a} fumbles: {'no stamina' if e.get('exhausted') else 'not ready yet'}",
            "cast": lambda: f"{a} casts {e['spell']} ({e['ms']} ms)",
            "castfeint": lambda: f"{a} breaks off {e['spell']} at the {e['pct']} % mark: {e['lost']} reagent(s) lost",
            "missile": lambda: f"{a}'s {e['item']} flies at {e['speed']:.1f} tiles/s",
            "shoot": lambda: f"{a} looses a {e['item']} at {e['speed']:.1f} tiles/s",
            "land": lambda: f"{e['item']} comes down ({e['reason']}) after {e['ms']} ms",
        }.get(k, lambda: json.dumps(e))()
        self.log.insert("end", f"{ms:10.0f} ms  {detail}\n")
        self.log.see("end")

        if int(self.log.index("end-1c").split(".")[0]) > 400:
            self.log.delete("1.0", "50.0")

    # ------------------------------------------------------------- views

    def draw_keys(self):
        c = self.keys
        c.delete("all")
        i = self.inputs
        now = time.time()

        def key(x, y, w, label, on, colour="#e0c040"):
            c.create_rectangle(x, y, x + w, y + 26, fill=colour if on else "#2a2a2a", outline="#505050")
            c.create_text(x + w / 2, y + 13, text=label, fill="#000000" if on else "#909090",
                          font=("Consolas", 10, "bold"))

        # Keyboard: Q W E / A S D, with Tab (war mode), Ctrl and Shift.
        key(10, 8, 34, "Tab", i.get("war"), "#d04a4a")
        key(48, 8, 30, "Q", i.get("q"))
        key(82, 8, 30, "W", i.get("w"))
        key(116, 8, 30, "E", i.get("e"))
        key(150, 8, 30, "R", i.get("r"), "#5f9fdf")
        key(10, 38, 34, "Ctrl", i.get("ctrl"))
        key(56, 38, 30, "A", i.get("a"))
        key(90, 38, 30, "S", i.get("s"))
        key(124, 38, 30, "D", i.get("d"))
        key(158, 38, 30, "G", i.get("g"))
        key(10, 68, 76, "Shift", i.get("shift"))
        key(92, 68, 96, "Space", i.get("space"), "#40d0ff")

        # Mouse: left and right buttons, the wheel between.
        mx = 190
        c.create_rectangle(mx, 8, mx + 80, 90, outline="#505050", fill="#202020")
        c.create_rectangle(mx, 8, mx + 36, 44, fill="#e0c040" if i.get("lmb") else "#2a2a2a", outline="#505050")
        c.create_rectangle(mx + 44, 8, mx + 80, 44, fill="#3fbf6f" if i.get("rmb") else "#2a2a2a", outline="#505050")
        c.create_text(mx + 18, 26, text="L", fill="#909090", font=("Consolas", 10, "bold"))
        c.create_text(mx + 62, 26, text="R", fill="#909090", font=("Consolas", 10, "bold"))
        up = now < self.wheel_flash["up"]
        down = now < self.wheel_flash["down"]
        c.create_polygon(mx + 40, 12, mx + 36, 22, mx + 44, 22, fill="#e0c040" if up else "#404040")
        c.create_polygon(mx + 40, 40, mx + 36, 30, mx + 44, 30, fill="#e0c040" if down else "#404040")

        # Mode and what the inputs mean.
        legend = ("war mode" if i.get("war") else "peace mode") + ("   CHAT OPEN (keys type)" if i.get("chat") else "")
        c.create_text(290, 12, text=legend, fill="#d04a4a" if i.get("war") else "#909090", anchor="nw",
                      font=("Consolas", 10, "bold"))
        c.create_text(290, 32, text="L strike (hold: charge)   wheel up stab / down overhead   Q feint   right tap: parry   "
                                    "other attack during windup: morph",
                      fill="#707070", anchor="nw", font=("Consolas", 9))
        c.create_text(290, 48, text="R hold: block (shield, or fists when empty-handed) / throw   Space: jump   "
                                    "E pick up   G drop",
                      fill="#707070", anchor="nw", font=("Consolas", 9))
        c.create_text(290, 48, text="WASD move (facing held on cursor)   Shift sprint   Ctrl crouch   R held block / throw   "
                                    "E pick up   G drop",
                      fill="#707070", anchor="nw", font=("Consolas", 9))

        # What the last inputs produced, fading out.
        self.action_flash = [f for f in self.action_flash if f[0] > now]
        x = 290

        for until, text, colour in self.action_flash[-4:]:
            c.create_text(x, 66, text=text, fill=colour, anchor="nw", font=("Consolas", 14, "bold"))
            x += 14 * len(text) + 20

    def live(self):
        return [(who, s) for who, s in self.states.items() if self.tick - self.seen.get(who, 0) < 60]

    def draw_rows(self):
        c = self.rows
        c.delete("all")
        width = int(c.winfo_width()) or 760
        y = 8

        for who, s in sorted(self.live(), key=lambda p: p[1].get("an", "")):
            name = s.get("an", str(who))
            phase = s.get("phase", "idle")
            frame = s.get("frame")
            line1 = (f"{name}  stam {s['stam']}/{s['stamMax']}  hits {s['hits']}/{s['hitsMax']}  "
                     f"{'WAR' if s.get('war') else 'peace'}  speed {math.hypot(s.get('vx', 0), s.get('vy', 0)):.2f} t/s")
            line2 = f"{phase}" + (f"  {s.get('pms', 0)}/{s.get('ptot', 0)} ms" if phase != "idle" else "")

            if frame is not None and frame >= 0:
                line2 += f"  {s.get('type', '')} group {s.get('group')} frame {frame}"

            if s.get("phase") == "Release":
                line2 += f"  reach {s.get('share', 0):.0%} of {s.get('reachFull', 0):.2f} tiles"

            c.create_text(8, y, text=line1, fill="#e0e0e0", anchor="nw", font=("Consolas", 10, "bold"))
            c.create_text(8, y + 16, text=line2, fill="#b0b0b0", anchor="nw", font=("Consolas", 9))
            self.draw_timeline(c, who, 8, y + 34, width - 16, 26)
            y += 76

    def draw_timeline(self, c, who, x0, y0, w, h):
        act = self.activities.get(who)
        c.create_rectangle(x0, y0, x0 + w, y0 + h, outline="#404040")

        if act is None or not act.segments:
            return

        start = act.start
        end = act.end_tick(self.tick)
        total = max(end - start, 1)
        px = lambda t: x0 + (t - start) / total * w

        for phase, s0, s1 in act.segments:
            s1 = self.tick if s1 is None else s1
            c.create_rectangle(px(s0), y0, px(s1), y0 + h, fill=COLOURS.get(phase, "#606060"), outline="")
            if px(s1) - px(s0) > 40:
                c.create_text(px(s0) + 3, y0 + 2, text=f"{phase} {(s1 - s0) * TICK_MS:.0f}", fill="#000000",
                              anchor="nw", font=("Consolas", 8))

        # Reach share of each release tick, as a bar rising from the bottom.
        for t, share in act.shares:
            c.create_line(px(t), y0 + h, px(t), y0 + h - share * (h - 4), fill="#ffd0d0", width=2)

        # Release frame boundaries.
        release = next((seg for seg in act.segments if seg[0] == "Release"), None)

        if release and act.frames:
            first, last, ms = act.frames
            n = last - first + 1

            # Spaced by the planned release time, but a release cut short (parried, chambered,
            # clashed) ends early: no ticks past its real end.
            release_end = self.tick if release[2] is None else release[2]

            for i in range(n):
                t = release[1] + i * (ms / TICK_MS) / n

                if t > release_end:
                    break

                c.create_line(px(t), y0 - 3, px(t), y0 + 3, fill="#ffffff")
                c.create_text(px(t) + 2, y0 + h + 1, text=str(first + i), fill="#c0c0c0", anchor="nw",
                              font=("Consolas", 7))

        for t, kind in act.events:
            c.create_line(px(t), y0 - 4, px(t), y0 + h + 4, fill=EVENT_MARK[kind], width=3)
            c.create_text(px(t), y0 - 5, text=kind, fill=EVENT_MARK[kind], anchor="s", font=("Consolas", 8, "bold"))

        if end == self.tick:
            c.create_line(px(self.tick), y0, px(self.tick), y0 + h, fill="#ffff00")

    def draw_map(self):
        c = self.map
        c.delete("all")
        live = self.live()

        if not live:
            return

        # Centre on the first realtime player (one with velocity data), else the first combatant.
        centre = next((s for _, s in live if "vx" in s), live[0][1])
        cx, cy, scale = 210, 210, 42  # pixels per tile: about 5 tiles each way, for throws
        r = math.sqrt(0.5)

        def screen(x, y):
            dx, dy = x - centre["x"], y - centre["y"]
            return cx + (dx - dy) * r * scale, cy + (dx + dy) * r * scale

        def vector(vx, vy, length):
            n = math.hypot(vx, vy) or 1
            return (vx - vy) * r / n * length, (vx + vy) * r / n * length

        for i in range(-6, 7):  # tile grid
            a = screen(centre["x"] // 1 + i, centre["y"] // 1 - 6)
            b = screen(centre["x"] // 1 + i, centre["y"] // 1 + 7)
            c.create_line(*a, *b, fill="#262626")
            a = screen(centre["x"] // 1 - 6, centre["y"] // 1 + i)
            b = screen(centre["x"] // 1 + 7, centre["y"] // 1 + i)
            c.create_line(*a, *b, fill="#262626")

        for _, s in live:
            x, y = screen(s["x"], s["y"])
            br = BODY_RADIUS * scale
            colour = COLOURS.get(s.get("phase"), "#c0c0c0")

            # A couch's corridor on the mount's heading, out to its reach, couchHalfWidth either side: strips shaded
            # by their share of the damage (full on the centre line, couchEdge at the edge), outlined once lowered,
            # filled when held.
            if "couchx" in s:
                reach = s.get("couchReach", s["reachFull"]) * scale
                fx, fy = vector(s["couchx"], s["couchy"], 1)
                fn = math.hypot(fx, fy) or 1
                fx, fy = fx / fn, fy / fn
                sx, sy = -fy, fx  # the screen view is the world turned 45 degrees and scaled evenly
                half = s.get("couchHalfWidth", 0.55) * scale
                strips = 9
                held = s.get("phase") == "Couched"

                for i in range(strips):
                    a0 = (i / strips * 2 - 1) * half
                    a1 = ((i + 1) / strips * 2 - 1) * half
                    off = abs((i + 0.5) / strips * 2 - 1)  # 0 on the centre line, 1 at the edge
                    share = 1 - (1 - s["couchEdge"]) * off
                    level = int(60 + 150 * share) if held else int(40 + 60 * share)
                    pts = [x + sx * a0, y + sy * a0, x + sx * a1, y + sy * a1,
                           x + sx * a1 + fx * reach, y + sy * a1 + fy * reach, x + sx * a0 + fx * reach, y + sy * a0 + fy * reach]
                    c.create_polygon(*pts, fill=f"#{level:02x}{level // 3:02x}10", outline="")

                c.create_polygon(x - sx * half, y - sy * half, x + sx * half, y + sy * half,
                                 x + sx * half + fx * reach, y + sy * half + fy * reach,
                                 x - sx * half + fx * reach, y - sy * half + fy * reach,
                                 fill="", outline="#e0b050" if held else "#806030")
                tip = vector(s["couchx"], s["couchy"], reach + 10)
                c.create_text(x + tip[0], y + tip[1],
                              text=f"{s['couchCentre']} / {s['couchEdgeDmg']}\n{s['couchSpeed']:.0%}",
                              fill="#e0b050", font=("Consolas", 8))

            # Reach wedge of a release in progress.
            if s.get("phase") == "Release" and s.get("share", 0) > 0:
                reach = s["reachFull"] * s["share"] * scale
                ax, ay = vector(s["caimx"], s["caimy"], 1)
                heading = math.degrees(math.atan2(-ay, ax))
                arc = s.get("arc", 90)
                c.create_arc(x - reach, y - reach, x + reach, y + reach, start=heading - arc / 2, extent=arc,
                             fill="#5a1a1a", outline="#d04a4a")

            c.create_oval(x - br, y - br, x + br, y + br, outline=colour, width=2)
            fx, fy = DIR_VECTORS[s.get("dir", 0)]
            ex, ey = vector(fx, fy, br)
            c.create_line(x, y, x + ex, y + ey, fill="#ffffff", width=2)

            if s.get("aimx") or s.get("aimy"):
                ax, ay = vector(s["aimx"], s["aimy"], br * 2.2)
                c.create_line(x, y, x + ax, y + ay, fill="#4a7bd0", dash=(3, 2))

            c.create_text(x, y + br + 8, text=s.get("an", ""), fill="#d0d0d0", font=("Consolas", 8))

        # Items in the air: a shadow on the ground, the item lifted by its height.
        for fid, f in list(self.flights.items()):
            if self.tick - f["t"] > 10:
                self.flights.pop(fid, None)
                continue

            gx, gy = screen(f["x"], f["y"])
            lift = f["h"] * scale
            c.create_oval(gx - 5, gy - 3, gx + 5, gy + 3, fill="#000000", outline="")
            c.create_line(gx, gy, gx, gy - lift, fill="#504020", dash=(2, 2))
            c.create_oval(gx - 4, gy - lift - 4, gx + 4, gy - lift + 4, fill="#e0b050", outline="#ffffff")
            c.create_text(gx + 8, gy - lift, text=f"{f['item']} {f['h'] * 123:.0f} cm", fill="#e0b050", anchor="w",
                          font=("Consolas", 8))


def main():
    port = int(sys.argv[1]) if len(sys.argv) > 1 else 2594
    client_port = int(sys.argv[2]) if len(sys.argv) > 2 else 2595
    root = tk.Tk()
    Panel(root, port, client_port)
    root.mainloop()


if __name__ == "__main__":
    main()
