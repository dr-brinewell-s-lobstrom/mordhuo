### MORDHUO

# Ultima Online, Realtime: Pixel-Precise Movement and Mordhau-Style Melee

The classic, pre-T2A Ultima Online world, rendered with its original sprites, rebuilt on a
server-authoritative realtime simulation: free 360-degree movement in continuous space with
momentum and skidding, solid bodies, and melee decided by timing, parries and footwork instead
of click-to-target autoswing, with attacks, charges, feints, morphs, combos, ripostes, parries,
chambers, clashes, held shield blocks and throws modelled on Mordhau's own numbers.

UO already sits halfway between turn-based and realtime combat. MORDHUO takes it the rest of the
way: fully realtime, and pixel-precise instead of tile-based.

**Where it stands (2026-10-10):** Phases 0–2 done (setup, research, continuous movement); Phase 4
(realtime melee) well advanced and playable against dummies, NPCs and a second local client. See
§5 for the slice-by-slice status, §8 for the design and rulings, §9 for every tunable value.

**Deployment (2026-10-11):** the first public shard is going up on a DigitalOcean droplet
(`server.mordhuo.com:2593`), and players download a ready-to-run client from <https://mordhuo.com>.
See §10.

---

## Admin Primer — ModernUO staff commands

*Keep this section at the top of the file (Captain, 2026-10-10). Checked against this server's
code.*

Commands are typed in the game's chat line, starting with `[` (`commandsystem.prefix`). The
owner account has every one of them.

### Getting around

| Command | Does |
|---|---|
| `[where` | Shows your coordinates and map |
| `[go` | Opens a location menu, organised by region (Britain, dungeons…) |
| `[go 1496 1628 10` | Jumps straight to X Y Z |
| `[tele` | Click any spot on screen to teleport there |
| `[hide` / `[unhide` | Become invisible to players / visible again |

### Making and inspecting things

| Command | Does |
|---|---|
| `[add Katana` | Creates an item by type name, then you click where to put it. `[add` alone opens a search menu |
| `[add WoodenChest`, `[add PlateChest`, `[add Orc` | Containers, armor, monsters: every item and creature has a type name |
| `[props` | Click something to open its property sheet and edit any value |
| `[set Hits 100` | Click a target to set one property directly |
| `[dupe` | Click an item to copy it |
| `[remove` / `[delete` | Click something to remove it |
| `[kill` / `[res` | Kill or resurrect whatever you click |

### Characters and skills

| Command | Does |
|---|---|
| `[skills` | Click a character to view and edit their skills |
| `[setskill Tactics 50` | Set one skill on a target |
| `[setallskills 0` | Set every skill on a target. Useful for building low-skill test characters |

### Hitting many things at once

Put a modifier before any command:
- `[m remove` repeats the command on everything you click, until you press Esc.
- `[area delete` clicks two corners and deletes everything between them.
- `[self set Hue 33` applies the command to yourself.
- `[global`, `[region` and `[online` exist too. Use them carefully.

### Server

| Command | Does |
|---|---|
| `[save` | Save the world now. It also autosaves every 5 minutes |
| `[admin` | Admin panel: accounts, server info and more |
| `[help` | Lists every command available at your access level |

### MORDHUO commands

| Command | Does |
|---|---|
| `[GenArena east` | Builds the test arena: target the first chest's spot (the row of 11 supply chests runs east; also `north`/`south`/`west`), then a second spot for the training dummies: a still one, a swinging one, "a fast-reacting, gullible parry dummy" (commits to a parry partway through a windup: falls for feints and morphs) and "a GM parry dummy" (parries as each release begins), 3 tiles apart (Esc skips). Re-running replaces both. The ground around the pieces becomes a **practice arena** at once (no crimes, no guards; 4.3i). The bandages-and-potions chest also keeps 1000 gold; players may rearrange what they lift from a chest back into the same chest (4.15) |
| `[MovementReload` | Re-reads `Configuration/Mordhuo/movement.json` and sends the values to every client |
| `[CombatReload` | Re-reads `Configuration/Mordhuo/combat.json` |
| `[GenWorldPreT2A` | Populates Felucca as pre-T2A Britannia: doors, decoration, signs, teleporters, moongates and 1,531 spawners, from the curated lists `tools/pret2a.py` writes. Slow (the server pauses); safe to run again; `[save` afterwards. Use this, **not** `[Decorate`, `[TelGen` or the stock spawn files, which place every era's content |

### Monitoring panel

`python -I tools/combatpanel.py` (from the `mordhuo` folder) opens a window fed live by the server
and the client over 127.0.0.1 only (server feed 2594, client input feed 2595):
- the MORDHUO keys and mouse buttons lit as you press them, and a flash of what each produced
- each combatant's stamina, hits, phase and frame, and a to-scale timeline of the current attack,
  parry, held block or throw, with release frames, reach per tick and hit / parry / chamber /
  clash / miss markers
- an overhead view with bodies, facing, aim, reach wedges and items in flight (height and shadow)
- an event log in milliseconds

It reconnects by itself across server and client restarts.

### Two things to know for testing

1. **Staff characters can't be hurt.** ModernUO makes them *Blessed*, and starts them in Green
   Acres (5445, 1153). A blessed character can't deal harm either: no hits land and no parries
   happen, in either direction. Either type `[set Blessed false` and target yourself, or test
   with an ordinary player character (log in with a new account name to create one; that
   account starts in the city you choose). Staff also skip range checks: a GM opens containers
   from any distance, so test reach with a player account. Never lower your own access level to
   Player: with no second staff account, nothing could raise it back.
2. **Populate with `[GenWorldPreT2A`, not the stock generators.** `[Decorate`, `[TelGen`,
   `[SignGen` and `[ImportSpawners` on the stock files, and `[GenChamps`, `[GenKhaldun` and similar,
   place every era's content. `[CreateWorld` and `[XmlLoad` don't exist in ModernUO (they're ServUO
   and XmlSpawner commands).
3. **Shard rules** (§10, *Shard rules*): every skill attempt gains 5.0 (700 total, locks decide), **death sets all skills to 0** (players
   only; staff are blessed anyway), no town guards. Test characters lose their skills when they
   die, here as on the droplet.


---

## Weapon Table — UO weapons and their Mordhau profiles

What the server uses now, from the live `combat.json`. Regenerate after tuning:
`python -I tools/weapontable.py uodata repos/ModernUO/Distribution/Configuration/Mordhuo/combat.json`.

- **All times are milliseconds.** *Windup*: from the press to the swing. *Release*: the damage
  window. *Recovery*: after the release. *Combo*: the windup of an attack chained out of a
  release (4.3c).
- **Overhead** uses the strike figures for now. A whiff adds miss recovery: strike and
  overhead 550, stab 400.
- **Reach** (centre to centre) = arm 60 cm + blade length + target body 40 cm, at 123 cm per
  tile. Only the blade's outer half hurts, and each release frame has its own reach share (4.2c).
- **Hands** decide the swing animations: 1H uses 9/10/11, 2H uses 13/14/12 (§8.9).
- **Stamina** (Mordhau's economy): only a *miss* costs stamina; a *hit* refunds some; a parried
  attack costs the attacker nothing. *Parry drain* is what a parried blow costs the defender,
  less the defender's *drain negation* (a shield's, when carrying one).
- **Mapping:** the §8.6 draft, with the picks noted there. Changing a weapon's profile is an
  edit to `Weapons` in `combat.json`, then `[CombatReload`.

| UO weapon | Hands | Mordhau weapon | Length (cm) | Reach (tiles) | Strike windup | Strike release | Strike recovery | Strike combo | Stab windup | Stab release | Stab recovery | Stab combo | Miss cost (strike / stab) | Hit refund | Parry drain | Drain negation |
| --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- |
| Dagger | 1H | Dagger | 45 | 1.18 | 400 | 400 | 700 | 625 | 425 | 350 | 700 | 650 | 5 / 5 | 5 | 15 | 6 |
| Butcher Knife | 1H | Dagger | 45 | 1.18 | 400 | 400 | 700 | 625 | 425 | 350 | 700 | 650 | 5 / 5 | 5 | 15 | 6 |
| Skinning Knife | 1H | Dagger | 45 | 1.18 | 400 | 400 | 700 | 625 | 425 | 350 | 700 | 650 | 5 / 5 | 5 | 15 | 6 |
| Cleaver | 1H | Cleaver | 45 | 1.18 | 450 | 450 | 700 | 650 | 500 | 350 | 700 | 725 | 7 / 6 | 5 | 17 | 7 |
| Broadsword | 1H | Bastard Sword | 90 | 1.54 | 525 | 500 | 700 | 675 | 575 | 325 | 700 | 800 | 7 / 7 | 10 | 18 | 13 |
| Katana | 1H | Bastard Sword | 90 | 1.54 | 525 | 500 | 700 | 675 | 575 | 325 | 700 | 800 | 7 / 7 | 10 | 18 | 13 |
| Longsword | 1H | Longsword | 105 | 1.67 | 550 | 525 | 700 | 725 | 625 | 350 | 700 | 875 | 8 / 8 | 10 | 18 | 12 |
| Thin Longsword | 1H | Longsword | 105 | 1.67 | 550 | 525 | 700 | 725 | 625 | 350 | 700 | 875 | 8 / 8 | 10 | 18 | 12 |
| Viking Sword | 1H | Arming Sword | 75 | 1.42 | 475 | 475 | 700 | 675 | 500 | 350 | 700 | 725 | 6 / 6 | 10 | 17 | 11 |
| Cutlass | 1H | Falchion | 75 | 1.42 | 500 | 500 | 700 | 675 | 550 | 350 | 700 | 775 | 6 / 6 | 10 | 19 | 12 |
| Scimitar | 1H | Messer | 98 | 1.61 | 525 | 525 | 700 | 675 | 600 | 350 | 700 | 825 | 10 / 9 | 10 | 20 | 13 |
| Kryss | 1H | Rapier | 89 | 1.54 | 450 | 475 | 700 | 675 | 475 | 350 | 700 | 700 | 7 / 8 | 5 | 15 | 10 |
| Short Spear | 2H | Short Spear | 120 | 1.79 | 550 | 475 | 700 | 775 | 600 | 325 | 700 | 825 | 8 / 10 | 5 | 16 | 12 |
| War Fork | 1H | Short Spear | 120 | 1.79 | 550 | 475 | 700 | 775 | 600 | 325 | 700 | 825 | 8 / 10 | 5 | 16 | 12 |
| Spear | 2H | Spear | 180 | 2.28 | 625 | 475 | 700 | 950 | 650 | 325 | 700 | 925 | 13 / 13 | 10 | 17 | 11 |
| Pitchfork | 2H | Spear | 180 | 2.28 | 625 | 475 | 700 | 950 | 650 | 325 | 700 | 925 | 13 / 13 | 10 | 17 | 11 |
| Axe | 2H | Heavy Handaxe | 70 | 1.38 | 650 | 475 | 700 | 725 | 625 | 350 | 700 | 725 | 9 / 9 | 10 | 19 | 12 |
| Hatchet | 2H | Axe | 60 | 1.30 | 500 | 500 | 700 | 550 | 450 | 350 | 700 | 700 | 7 / 6 | 5 | 19 | 11 |
| War Axe | 1H | War Axe | 65 | 1.34 | 625 | 500 | 700 | 700 | 575 | 350 | 700 | 825 | 12 / 7 | 5 | 20 | 13 |
| Battle Axe | 2H | Battle Axe | 90 | 1.54 | 625 | 500 | 700 | 800 | 550 | 350 | 700 | 800 | 9 / 8 | 5 | 19 | 13 |
| Double Axe | 2H | Battle Axe | 90 | 1.54 | 625 | 500 | 700 | 800 | 550 | 350 | 700 | 800 | 9 / 8 | 5 | 19 | 13 |
| Two Handed Axe | 2H | Battle Axe | 90 | 1.54 | 625 | 500 | 700 | 800 | 550 | 350 | 700 | 800 | 9 / 8 | 5 | 19 | 13 |
| Large Battle Axe | 2H | Pole Axe | 110 | 1.71 | 600 | 500 | 700 | 775 | 650 | 325 | 700 | 875 | 9 / 9 | 10 | 18 | 13 |
| Executioners Axe | 2H | Exec Sword | 110 | 1.71 | 650 | 500 | 700 | 850 | 625 | 350 | 700 | 850 | 12 / 9 | 10 | 20 | 13 |
| Pickaxe | 1H | Heavy Handaxe | 70 | 1.38 | 650 | 475 | 700 | 725 | 625 | 350 | 700 | 725 | 9 / 9 | 10 | 19 | 12 |
| Club | 1H | Mace | 60 | 1.30 | 625 | 475 | 700 | 850 | 475 | 350 | 700 | 725 | 10 / 7 | 10 | 19 | 13 |
| Mace | 1H | Mace | 60 | 1.30 | 625 | 475 | 700 | 850 | 475 | 350 | 700 | 725 | 10 / 7 | 10 | 19 | 13 |
| War Mace | 1H | Eveningstar | 90 | 1.54 | 675 | 500 | 700 | 850 | 625 | 325 | 700 | 900 | 13 / 12 | 10 | 21 | 13 |
| Hammer Pick | 1H | Warhammer | 60 | 1.30 | 475 | 475 | 700 | 700 | 500 | 350 | 700 | 775 | 7 / 6 | 10 | 19 | 11 |
| War Hammer | 2H | Maul | 60 | 1.30 | 725 | 475 | 900 | 900 | 650 | 350 | 700 | 925 | 13 / 11 | 10 | 24 | 13 |
| Maul | 1H | Maul | 60 | 1.30 | 725 | 475 | 900 | 900 | 650 | 350 | 700 | 925 | 13 / 11 | 10 | 24 | 13 |
| Quarter Staff | 2H | Quarter Staff | 120 | 1.79 | 525 | 425 | 700 | 725 | 550 | 350 | 700 | 775 | 8 / 8 | 5 | 17 | 10 |
| Gnarled Staff | 2H | Quarter Staff | 120 | 1.79 | 525 | 425 | 700 | 725 | 550 | 350 | 700 | 775 | 8 / 8 | 5 | 17 | 10 |
| Black Staff | 2H | Quarter Staff | 120 | 1.79 | 525 | 425 | 700 | 725 | 550 | 350 | 700 | 775 | 8 / 8 | 5 | 17 | 10 |
| Shepherds Crook | 2H | Quarter Staff | 120 | 1.79 | 525 | 425 | 700 | 725 | 550 | 350 | 700 | 775 | 8 / 8 | 5 | 17 | 10 |
| Bardiche | 2H | Bardiche | 105 | 1.67 | 625 | 500 | 700 | 800 | 600 | 350 | 700 | 850 | 10 / 9 | 10 | 20 | 13 |
| Halberd | 2H | Halberd | 135 | 1.91 | 625 | 500 | 700 | 825 | 675 | 325 | 700 | 925 | 13 / 13 | 10 | 19 | 13 |
| Fists | — | Fists | 35 | 1.10 | 475 | 450 | 700 | 650 | 450 | 325 | 700 | 625 | 9 / 5 | 10 | 10 | 4 |
| Bow | 2H | — (ranged; classic combat) |  |  |  |  |  |  |  |  |  |  |  |  |  |  |
| Crossbow | 2H | — (ranged; classic combat) |  |  |  |  |  |  |  |  |  |  |  |  |  |  |
| Heavy Crossbow | 2H | — (ranged; classic combat) |  |  |  |  |  |  |  |  |  |  |  |  |  |  |

| Unused Mordhau weapon | Length (cm) | Strike windup | Strike release | Strike recovery | Stab windup | Stab release | Stab recovery |
| --- | --- | --- | --- | --- | --- | --- | --- |
| Short Sword | 60 | 475 | 450 | 700 | 475 | 350 | 700 |
| Training Sword | 105 | 550 | 525 | 700 | 600 | 350 | 700 |
| Billhook | 130 | 600 | 500 | 700 | 600 | 325 | 700 |
| Estoc | 120 | 525 | 500 | 700 | 600 | 375 | 700 |
| Greatsword | 120 | 575 | 525 | 700 | 650 | 350 | 700 |
| Zweihander | 135 | 650 | 525 | 700 | 675 | 325 | 700 |

---

## 1. Captain's Directives

These govern every design decision. Where a technical recommendation conflicts with them, they win.

1. **Original assets only.** Every sprite and animation is UO's own 2D art, including the
   per-layer equipment animations that change a character's look with their gear. No 3D models,
   no new art, no retargeted animation. GPU acceleration of 2D sprites is fine. The data set is the
   modern Classic client's (2026-10-10): its standard characters and classic equipment are the
   original sprites, plus later additions. Era is enforced by the content and rules the server
   offers, not by the data files.
2. **No T2A.** Pre-T2A only: ModernUO `Expansion.None`, Felucca only. Later-era art in the data
   stays unused. Where it appears on its own (spawns, decoration, loot), it is weeded out.
   **And certainly nothing from UO:R** *(Captain, 2026-10-10)*: no weapon special moves (concussion,
   crushing, paralyzing blows), no young players. `Expansion.None` turns off what ModernUO gates on
   `Core.T2A`/`Core.UOR`; anything it forgot to gate is gated in our fork (so far: the polearm
   concussion blow, young status, bulk order deeds, passive Detect Hidden, veteran rewards).
   **Exception:** the lance (Age of Shadows), for couching (Captain, 2026-10-13; 4.20).
3. **Movement first.** Pixel-precise isometric movement through 360 degrees, not 8-way, with
   acceleration and skidding to a stop. Combat work starts only once movement looks right.
   Character position is pixel-precise on **both client and server**; the server's tile-by-tile
   movement is replaced, not smoothed over (hybrid position, §4).
4. **Then realtime combat.** Replace click-to-target autoswing with a Mordhau-like realtime combat
   set, **keeping the original animations**. That needs fine control over animation playback and
   damage triggered on specific animation frames, which vary by **gear and by skill**.
5. **Player skill beats character skill.** An experienced player with low in-game skills (Tactics
   and the rest) must be able to defeat a better-geared, higher-skilled character through better
   timing, parries and movement. Character skill and gear tilt the odds; they never decide them.
   *Clarified (Captain, 2026-10-11):* skill and gear set damage exactly as in UO. What's gone is
   UO's chance to whiff: whether a blow, arrow or spell connects is decided by the player (reach,
   range, aim, timing, movement).
6. **Server-authoritative.** The client predicts for responsiveness. The server decides.
7. **Containment.** All work and files live in the `mordhuo` folder (the Captain moved it
   once, on 2026-10-11, out of another project tree). Everything else beside it is the
   Captain's personal setups for other servers: **copy from it, never modify it, and never point
   MORDHUO's client or server at it.** Every path in every config resolves inside the folder, and
   the server's and client's data paths are **relative**, so the folder can move again without
   edits (only the git-ignored build caches, `obj/`, need clearing after a move). Publishing only
   with the Captain's go on the exact contents (the publication rule); `dist/` is published (§2).

---

## 2. Layout

**"Deploy"** *(Captain, 2026-10-25: "a 'deploy' request means rebuilding the local clients as needed,
immediately, terminating them if running if required, rebuilding the local and droplet server as needed,
restarting servers as needed with no regard for save state or active players, push dist and update docs
including website/index.html and MORDHUO-CHANGELOG.md and any others ... goal is to execute the deployment
without delay regardless of the in-game disruption")* means, in whatever order the work needs, at once:
- **Clients:** rebuild `localclient`, `adminclient/MORDHUO` and the player package (`website/mordhuo.zip`)
  as the change needs, closing any running `mordhuo.exe` first.
- **Servers:** rebuild and restart the local shard and the droplet as needed: no waiting for an autosave,
  no regard for who is logged in or what is unsaved.
- **`dist/`:** export, commit and push. The export (`python -I tools/export.py`) also **copies `MORDHUO.md`, `GTUO.md`,
  `BOATS.md` and `FEATURELIST.md` into `dist/`** every time (Captain, 2026-11-03), so **those four documents are published and
  must hold no private details**: no droplet or other IP addresses, no paths outside the project folder (the project folder itself is
  written `<mordhuo>`), no host or machine names (the dev machine is "the dev machine"), no real players' handles, no
  accounts or personal names, no links to private documents, and nothing of the owner's other tooling. Where such a
  detail is needed it lives in `deploy/` (private, never exported) and the document points there. The export refuses to
  copy a document with a known private pattern in it (`DOC_FORBIDDEN` in `tools/export.py`: add to it whenever something
  new turns up) and ends with the scan of all of `dist/`; `python -I tools/export.py --docs` copies and checks just these
  four. The export also ships the **water control panel** whole: `tools/waterpanel.py` and its shipped presets
  (`tools/water-presets/`, the default look "nice"; one's own presets are kept apart, in `build-check/water/presets/`).
  Write new text in them to that standard from the start. The versions before the 2026-11-03 scrub are kept in
  `deploy/docs-unscrubbed-2026-11-03/`.
- **Docs:** "update docs" below, with `MORDHUO-CHANGELOG.md` and `website/index.html` (`tools/changelog.py`)
  and the droplet's "Last update" line.
- **Website:** uploading `website/` to Cloudflare Pages is the Captain's, not part of a deploy: end each
  deploy with a reminder to upload it when the player package or `index.html` changed (Captain,
  2026-10-25: "'deploy' should merely remind me about Cloudflare deploy as you've already been doing,
  since i have to do it").

**"Deploy local"** is the same for the local clients and shard only: for what the Captain wants to test
before it goes live. **Local deploys are automatic** *(Captain, 2026-11-03: "always deploy local immediately
when ready, no hesitation or concern about my active connection/use of local")*: when a change is ready to
test, rebuild and restart the local shard (and clients, if they changed) at once, unasked, closing a running
`ModernUO.exe` or `mordhuo.exe` and skipping the autosave wait; never hold back for a connected player or
unsaved local state. Then say it's ready to test. The droplet is untouched by this. A plain "deploy" of an untested change is his call ("I have a pretty good instinct
about what kinds of changes require local testing before droplet deploy"); speak up only when it is a
high-risk change he hasn't tried locally that could crash the droplet, and otherwise deploy.

**"Update docs"** *(Captain, 2026-10-23: "'update docs' always means update MORDHUO.md, GTUO.md,
MORDHUO-CHANGELOG.md, FEATURELIST.md and the dist/README.md - and any others you think should be a
part of 'update docs'")* means all of these, every time:
- **`MORDHUO.md`**: the feature's row, procedures and rulings, and the droplet's "Last update" line.
- **`GTUO.md`**: anything touching the town, the townsfolk or the voices.
- **`BOATS.md`**: the New Boats plan and progress.
  (These go out in `dist/` with each deploy's export, so keep them free of private details: see "Deploy".)
- **`FEATURELIST.md`**: a line for each feature landed; read it whole for anything missed. Published in `dist/` like
  MORDHUO.md, GTUO.md and BOATS.md: no private details.
- **`dist/README.md`**: what players and shard owners read (features, shard rules, keys). Hand-written
  in `dist/`; it goes out with a `dist` commit and push.
- **`ADMINGUIDE.md`**: commands, settings and files (`tools/export.py` copies it into `dist/`).
- **`TODO.md`**: the item's status.
- **`MORDHUO-CHANGELOG.md`** and **`website/index.html`**: `python -I tools/changelog.py`, run after the
  commits (uploading the site stays the Captain's).
- Where they apply: `tuning/` (crowd behaviour), `stagecraft/STAGECRAFT.md` (the stage tooling and every film made with it), and the
  comments in `deploy/` scripts when a procedure changes.

| Path | Contents |
|---|---|
| `MORDHUO.md` | This plan |
| `FEATURELIST.md` | Every feature built, one short line each, most significant first (Captain, 2026-10-17). Add a line whenever a feature lands |
| `ADMINGUIDE.md` | Every staff command MORDHUO and GTUO add, with syntax and examples, the `[Gtuo` panel, the settings files, test triggers and launchers (Captain, 2026-10-18). Update it whenever a command or setting file is added. **Published** in `dist/` since 2026-10-22 (Captain: the repo is for spinning up a shard like ours): `tools/export.py` copies it, leaving out anything between `<!-- local … -->` and `<!-- /local -->` (the launchers); keep the dev machine's and the droplet's specifics and personal names inside such markers or out |
| `sim/` | **Shared movement library** (its own git repo): `Mordhuo.Sim` compiled into both client and server, and `Mordhuo.Sim.Check`, a scenario and invariant checker (`dotnet run --project sim/Mordhuo.Sim.Check`) |
| `repos/ModernUO/` | Server fork, branch `mordhuo` on upstream `d857f03b6` (2026-10-09). GPL-3.0. C#, .NET 10 |
| `repos/ClassicUO/` | Client fork, branch `mordhuo` on upstream `ee79d7ebc` (2026-09-29). BSD-2. C#, FNA, .NET 10 |
| `repos/ClassicUOMoshu/` | Reference only: ClassicUO fork with 3D renderer work. `2c5f033d1` (2026-05-25). BSD-2. Nothing usable (1.4); can be deleted |
| `uodata/` | **Live data set.** Copy of the modern Classic client's data files from the Captain's own client install (client 7.0.114.65): `*.uop`, `*.mul`, `*.idx`, `*.def`, English `*.enu`, `Multimap.rle` and the data `*.txt` files. 165 files, 2.9 GB. Left out: other languages, executables, DLLs, configs, music, logs, personal `Macros.txt`/`Keynames.txt`. **`Cliloc.enu` is stored uncompressed** since 2026-10-11 (for Razor; Captain: keep). The original, BWT-compressed, is `Cliloc.enu.bwt`; ClassicUO and ModernUO read either |
| `uodata1998/` | Reference only. The 1998 data set (client 1.25.32) from the Captain's 1998 client install, used for the first setup and retired 2026-10-10 (§3); still the pre-T2A art check for items |
| `uodata-stale/` | Out of use. `map0`–`map5.mul` and `mapdif*.mul` (2017–2022) found among the modern files: leftovers from an older install. ModernUO prefers `mapN.mul` over `mapNLegacyMUL.uop`; ClassicUO 7.x prefers the `.uop`. Left in place, server and client would read different maps (2026-10-10) |
| `ref/` | External reference data. `mordhau-weapons-2026-10-10.csv`: Mordhau weapon stats (§8.6). `mordhau-extract/`: assets read from the local Mordhau install with property dumps (`weapons/`, `shields/`, base attack motions; §8.7). `spritesheets/`: every player pose and swing, with weapons (1.2) |
| `tools/` | Project scripts (below) |
| `deploy/` | **Private.** Deployment material (§10): the droplet's SSH key pair (`mordhuo_sshkey.txt`, passphrase-protected, `.pub`), `serverinfo.txt` (IP), `cloudflare.txt` (account, domain, worker), `known_hosts` (the droplet's host key) and `server/`, the droplet's `modernuo.json`, `expansion.json` and `mordhuo.service` as installed. In no repo and never exported: `tools/export.py` is allowlist-only and its scan fails on any SSH key, and `dist/.gitignore` ignores `deploy/` and key files |
| `deployclient/` | **Client builds** (2026-10-11). `build.ps1` builds ClassicUO's plugin-capable release layout: `mordhuo.exe` (ClassicUO's launcher, `ClassicUO.Bootstrap`, .NET Framework 4.7.2, the plugin host Razor needs) and `cuo.dll` (the game as a NativeAOT shared library), with `settings.json`, `README.txt`, `LICENSES/`. Plugins load from `Data\Plugins\`; settings ask for `Razor/Razor.exe` there and skip it if missing. No arguments: the player package `deployclient/MORDHUO/`, zipped every build into `deployclient/MORDHUO.zip` and copied to `website/mordhuo.zip` (the Captain uploads the site), aimed at `server.mordhuo.com:2593`, UO folder found through EA's registry key, **no Razor** (its licence grants use, not redistribution), scanned for UO data, profiles and personal strings. `-Out`, `-Server`, `-Port`, `-UODir`, `-Razor` (copy `razor/` in), `-Preserve` (rebuild in place, keep settings and profiles, no scan). Needs the MSVC build tools. Until 2026-10-11 late it built one standalone native `mordhuo.exe`, which has no plugin host |
| `localclient/` | **The Captain's local client with Razor**: `mordhuo.exe`, local server `127.0.0.1:2593`, UO data `../uodata`, Razor in `Data\Plugins\Razor`. Rebuild: `deployclient/build.ps1 -Out <mordhuo>\localclient -Server 127.0.0.1 -UODir ../uodata -ClientVersion 7.0.114.65 -Razor -Preserve` (`uodata/` has no `client.exe` to read the version from) |
| `razor/` | Razor Community Edition as downloaded by the Captain (2026-10-11). Third-party; its licence grants use only |
| `adminclient/` | The Captain's client for the droplet (`adminclient/MORDHUO/mordhuo.exe`, `server.mordhuo.com`), with Razor, UO data `../../uodata` (it had auto-detected the Captain's own client install, the Captain's own setup), kept separate so admin profiles never touch `deployclient/`. Rebuild: `deployclient/build.ps1 -Out <mordhuo>\adminclient\MORDHUO -Razor -Preserve` |
| `launch/` | **Launchers** (2026-10-18), each opening its app as a tab in one Windows Terminal window, "MORDHUO", and never a second copy: `local-server.sh` (the local shard, logging to `modernuo-run.log`), `voice-model.sh`, `local-broker.sh`, `droplet-link.sh`, `droplet-broker.sh` (GTUO's, see GTUO.md §11b); `local.sh` (model, shard, broker), `droplet.sh` (model, link, droplet broker: what the droplet's voices need), `all.sh` (everything, after a reboot); `status.sh`; `stop-local-server.sh` (the shard and its broker, leaving the droplet's voice, waiting out an autosave minute; `[save` first). **After it, start again with `local.sh`, not `local-server.sh` alone:** the stop takes the local broker too, and the shard alone comes back voiceless (2026-10-23: the local townsfolk were on canned lines 04:15-05:30). The running check ignores shells and terminals (a command merely mentioning `ModernUO.exe` once made it refuse to start the server) |
| `website/` | What <https://mordhuo.com> serves (Cloudflare Pages, uploaded by the Captain): `index.html`, one link, and `mordhuo.zip`. Refresh the zip from `deployclient/` when the package changes |
| `build-check/` | Scratch: compile-check output, one-off patch scripts, the offline install test (`install_test.py`, `install-test/`). Disposable |
| `dist/` | **The shareable repository** on GitHub: public on 2026-10-10, **private since 2026-10-11** (the project runs its own shard; players get the client package instead, and `install.ps1` only serves someone running both client and server). Its own git repo; author the owner's chosen public name, with GitHub's noreply address (Captain's choice: no personal email in public; contact goes through Dr. Brinewell). The export writes the same author into the patches and fails if the personal email or surname appears. Hand-written there: `README.md`, `install.ps1`, `config/` templates, `LICENSE` (GPL-3.0), `.gitignore`. Generated by `python -I tools/export.py`: `MORDHUO.md`, `GTUO.md`, `BOATS.md` and `FEATURELIST.md` (the design documents and the feature list, copied whole after a
check for private details; since 2026-11-03), `ADMINGUIDE.md`, `patches/` (one squashed patch per fork, `upstream.json` with the pinned commits, ClassicUO's BSD-2 notice), `sim/` (tracked files only; MIT), `GTUO/` (the GTUO repo's tracked files, less `llama/results/` and `llama/droplet-link.py`; GPL-3.0 with the rest; since 2026-10-22, GTUO.md Ruling 33), `tools/` (allowlist: panel, weapon table, profile generator, sprite sheets). The export ends with a scan that fails on UO/Mordhau data, images, large files and personal strings. **Never pushed without the Captain's go on the exact contents** |

**Tools** (all `python -I tools/<name>.py`):

| Script | Does |
|---|---|
| `combatpanel.py` | The monitoring panel (admin primer) |
| `waterpanel.py` | The waves panel (4.43): `http://127.0.0.1:8770/`, every knob in `mordhuo-water.json` as a slider applied live, presets, reset, and the client's live values (`--client <folder>` for a client elsewhere) |
| `export.py` | Rebuilds the generated parts of `dist/` and scans it (not shipped itself) |
| `carrothold.py` | Measures the skinning knife's in-hand frames (handle and tip per frame, group and direction) and writes the client's `MordhuoCarrotHold.cs`, with a preview sheet of carrot against knife |
| `changelog.py` | Rebuilds `MORDHUO-CHANGELOG.md` from the four repositories' commits, and `website/index.html` from it: the whole changelog between `<!-- changelog -->` markers (the page's intro and shard rules are hand-written since 2026-10-21; a `<!-- readme -->` block, if one is put back, gets `dist/README.md` up to the shard rules' end) (the page's layout around them is the Captain's). Scans the page with `export.py`'s personal-string list (not shipped itself) |
| `weapontable.py` | The Weapon Table above, from the live `combat.json` |
| `mordhauprofiles.py` | Generates the server's `MordhauDefaults.cs` from the weapon sheet |
| `animsheet.py` | All sprite sheets (body poses, attacks, weapons through every swing) into `ref/spritesheets/` |
| `animframes.py` | Frame counts per animation group for a people body |
| `mordhaupak.py` | Read-only reader for Mordhau's v11 paks: `list`, `find`, `get`, `props` (scalars and 2D vectors) |
| `artcheck.py` | Which item graphics a data set contains; against `uodata1998/` it's the pre-T2A item check |
| `gumpcheck.py` | Which gump IDs a MUL data set contains |
| `animdump/` | C# console on ClassicUO's own asset loader (`dotnet run --project tools/animdump -c Release -- uodata <out> <body hex>...`): a body's groups as the client reads them, frames per group, a BMP strip each; `x com <group> <body>...` prints each frame's centre of mass. Needs ClassicUO's `zlib.dll` beside the built exe |
| `couchframes.py` | Which frame of the mounted attack (26 one-handed, 29 two-handed) reaches farthest with each couching weapon, per direction, with sheets to check by eye (`python -I tools/couchframes.py tools uodata <out>`) |
| `mountrear.py` | The rider's offsets during a horse's rear (client `MordhuoMountRear.cs`) from two `animdump com` lists |
| `loadbots/` | **Load tests** (C#, `dotnet build -c Release`): headless MORDHUO clients that log in like ClassicUO, create characters and move or fight by scenario (`idle`, `mill`, `run`, `fight`), ramping through bot counts, with a CSV of what each receives. `analyze.py` and `compare.py` join it with the server's and the camera client's logs. Against a public address they log in four at a time with 11 s between (§11, the rate limiter) |
| `pret2a.py` | Curates ModernUO's world data into pre-T2A Felucca for `[GenWorldPreT2A`: spawns (`Data/Spawns/mordhuo/felucca/`), decoration list, signs, teleporters (`Data/Mordhuo/`). Every era ruling is a list in this file (best guesses, 2026-10-11). `SPAWN_COUNT_FACTORS` makes chosen files denser: **WildLife ×3** (server `4b2df9621`; Captain, 2026-10-17: the stock wilderness was sparse, 179 wildlife spawners for all of Felucca and 2 within 250 tiles of Britain; 10,203 animals at most, was 3,401; outdoor monsters unchanged; GTUO's Director is to handle wildlife later). A running world takes a changed file with `[ImportSpawners Data/Spawns/mordhuo/felucca/<file>.json`, which replaces those spawners in place and refills them |

### Code map (as built)

**Server** — ModernUO, branch `mordhuo`, 36 files in `Projects/UOContent`, and since the netcode
study (§11, 2026-10-14) four in the engine, `Projects/Server`, changed at the Captain's request
(ModernUO's rule: no engine change without one):

| File | Role |
|---|---|
| `Mordhuo/Movement/MordhuoMovement.cs` | `0xFC` packet handler, 30 Hz pump, one controller per MORDHUO client, `movement.json`, `[MovementReload`, the `PressedAgainst` hook (a moving player held up against a body, reported after the trample; used by GTUO's riders easing townsfolk aside, unset without it) |
| `Mordhuo/Movement/MovementController.cs` | One player's simulation: inputs, tile steps through `Mobile.Move`, solid bodies, facing, running, dodge gating and stamina, stamina regen hook, the owner's snapshot (with the dodge state), and the state observers see (version, batch entry) |
| `Mordhuo/Movement/NetcodeConfig.cs` | `netcode.json`: tick rate (30 or 60), observer batches, idle suppression and heartbeat, near range and far cadence, classic-move suppression (§9) |
| `Mordhuo/Movement/ObserverSync.cs` | Protocol 6: one ObserverBatch per MORDHUO client per tick, with whoever in range is due (§11) |
| `Mordhuo/MordhuoNetStats.cs` | Once a second: traffic by kind, tick phases, CPU, GC, the event-loop profiler; `[NetStats`, `Logs/netstats-*.csv` (§11) |
| `Mordhuo/LoadTest.cs` | Load-test zombies kept around a point, and load-test characters kept alive, while `loadtest.json` exists (§9) |
| `Mordhuo/Combat/MordhuoCombat.cs` | Realtime combat: attacks (fists' three punches), charge, feint, morph, combo queue, riposte, parry, chamber, clash, blocks (held shield, fist block), flinch, knockback, swings stopped by obstacles, held block and its held pose, throw windup, NPC swings, stamina economy, dodge rules, disarm and stun, telemetry state |
| `Mordhuo/Combat/MordhuoKnockdown.cs` | The shove, punch knockdowns, the rules of being down (no harm, stepped over, the queued parry, the get-up grace), NPC knockdowns, and the `IsDown`/`KnockDown`/events API other content uses (4.5, 4.21). `MordhuoCombat` is a partial class across both files |
| `Mordhuo/Combat/CombatConfig.cs` | `combat.json`: every combat value, weapon and shield profiles, `[CombatReload` |
| `Mordhuo/Combat/MordhauDefaults.cs` | Generated weapon profiles and weapon mapping (`tools/mordhauprofiles.py`) |
| `Mordhuo/Combat/MordhuoMagic.cs` | Aimed magery: casting pose and feint, where a spell lands (character, tile, nobody), spell missiles, each spell's visual for an empty tile |
| `Mordhuo/Combat/MordhuoThrow.cs` | Things in flight: thrown and dropped items, arrows and bolts (aimed archery) and spell missiles: ballistics, bounces, the world met at the projectile's real height (`MapWorld` for the shared `Ballistics`), bodies along each tick's path between feet and head, a shot falling from the wall it struck, landing |
| `Mordhuo/MordhuoTelemetry.cs` | The local feed for the monitoring panel |
| `Mordhuo/ArenaSupplyChest.cs`, `GenArenaCommand.cs`, `TrainingDummy.cs` | The test arena |
| `Mordhuo/ArenaStableMaster.cs` | The arena's stable master, kept behind the chest row (4.36) |
| `Mordhuo/MordhuoEquip.cs` | E on an item in one's own pack: put on, swapping out what holds its slot or the hands it needs (4.35) |
| `Mordhuo/MordhuoArena.cs` | Practice arenas: a silent region kept around the arena pieces, outside any town's guard zone; since 2026-10-18 no longer a no-crime zone (Captain: combat is permitted everywhere; guards, players and witnesses enforce the law) |
| `Mordhuo/MordhuoRules.cs` | Shard rules from `modernuo.json`: skill gain multiplier, skills reset on death, guards on/off, training dummy gain cap |
| `Mordhuo/GenWorldCommand.cs` | `[GenWorldPreT2A` |
| `Mordhuo/MordhuoGifts.cs` | The `GoldGiven` hook: gold handed to a creature goes to it first, ahead of UO's lesson or thanks (which deleted the gold). Unset without GTUO, whose townsfolk keep it and count it against their grudges (GTUO.md 8.8) |
| `Mordhuo/Items/ChronicleBook.cs` | The Britain Chronicle, a blessed newspaper every player is given on login (if they carry none). Opened, it is set from the latest edition, from `ChronicleBook.Edition`: GTUO's Chronicle (GTUO.md 9.3), handed out by its town criers; unset without GTUO, an empty paper. `MordhuoRules.PlayerDied`: a player's death for GTUO, which the event generator doesn't reach |
| `Mordhuo/MordhuoMounts.cs` | Mount ownership: a rider's while ridden and 15 s after any dismount, then let go (no longer a follower, standing still, anyone's to take; 4.37) |
| `Mordhuo/Boats/MordhuoBoats.cs`, `BoatController.cs`, `BoatController.Flight.cs`, `BoatController.Dive.cs`, `MordhuoTorpedoes.cs`, `Items/PeriscopePart.cs` | New Boats (BOATS.md): `boats.json`, `[NewBoats`, the bridge, each boat's controller (exact position, steering, altitude, depth and what is hidden, `Protocol.BoatState`), torpedoes, coal, the plank drop, players logged out aboard; Set/Reset for GTUO's panel. Hooks in `BaseBoat` (fit in the air, carrying and turning those logged out aboard, only mobiles at deck height), `Plank` and `PlayerMobile.CanSee` |
| `Mordhuo/Items/Coal.cs` | A New Boat's fuel (the cook sells it, `Mobiles/Vendors/SBInfo/SBCook.cs`) |
| `Mordhuo/MordhuoVendorTax.cs` | The `VendorTax` hook: an optional tax (0-90%) on trade with NPC vendors, raising what players pay and lowering what they're paid, in the lists shown and the gold that changes hands, each tax reported; staff buy free. Unset without GTUO (its thrones set it, GTUO.md Ruling 40) |
| *Stock files, small hooks (2026-10-11):* `Skills/SkillCheck.cs` | Gain multiplier and dummy cap |
| `Regions/GuardedRegion.cs` | No guard candidates while guards are off |
| `Mobiles/Vendors/BaseVendor.cs` | `VendorTax` applied where buy and sell prices are shown and charged |
| `Multis/Boats/BaseBoat.cs` | `MordhuoMovement.Carry` before a boat moves or turns anyone aboard (4.40) |
| `Migrations/Server.Mordhuo.*.v0.json` | Serialization schemas for the chest and dummy |
| *Stock files, small hooks:* `UOContent.csproj` | Reference to `sim/` |
| `Network/Packets/IncomingMovementPackets.cs` | Legacy tile walking ignored for MORDHUO players |
| `Items/Weapons/BaseWeapon.cs` | Autoswing off for realtime players; NPC swings at them become realtime attacks; classic swing and hurt animations suppressed for realtime combatants. Bows and crossbows exempt from all three (classic archery) |
| `Spells/Base/Spell.cs` | Realtime casters move while casting (slowed); the casting pose hook; the prepaid sequence check for missiles; `MordhuoMagic.BeneficialCast` invoked where a beneficial spell lands on another (`CheckBSequence`), a generic hook unset without GTUO |
| `Spells/Targeting/SpellTarget.cs` | A realtime caster's spell at a mobile may be cast at any tile; routes the click to `MordhuoMagic` |
| `Spells/First/MagicArrow.cs`, `Spells/Third/Fireball.cs`, `Spells/Sixth/EnergyBolt.cs` | No homing missile or delayed damage when the spell flew aimed |
| `Items/Weapons/Ranged/BaseRanged.cs` | No classic shot for realtime players (they shoot by input, aimed archery); an NPC's shot at a realtime player is an aimed MORDHUO arrow (4.30) |
| `Mobiles/AI/ArcherAI.cs` | With no clear arc to a realtime target, a step back from one above, or toward one below (4.30) |
| `Items/Weapons/PoleArms/BasePoleArm.cs` | Concussion blow gated on UO:R like the other weapon special moves (Directive 2) |
| `Accounting/Account.cs` | No young status before UO:R (with `PlayerMobile.Young`) |
| `Engines/FeatureFlags/ContentFeatureFlags.cs` | Bulk orders and passive Detect Hidden off before UO:R, whatever their flags say (4.13) |
| `Engines/Veteran Rewards/RewardSystem.cs` | Veteran rewards off before UO:R (4.13) |
| `Items/Shields/BaseShield.cs` | UO's random skill parry off for realtime players |
| `Items/Containers/Container.cs` | Staff keep UO's 2-tile container reach when realtime |
| `Mobiles/PlayerMobile.cs` | Stamina regen paused while running; MORDHUO bodies may share a tile; pickup reach; no young status before UO:R |
| `Misc/Notoriety.cs` | Training dummies always attackable (striking one is no crime). The arena's own rule (everyone grey to everyone inside) removed 2026-10-18 |
| *Engine (netcode study):* `Server/Network/NetworkCounters.cs` | Running totals of traffic: packets and bytes out by packet id (0xBF and 0xFC by sub-command), before and after compression; bytes in; flushes |
| `Server/Network/NetState/NetState.cs`, `NetState.Network.cs` | Count each send, receive and flush into `NetworkCounters` |
| `Server/Mobiles/Mobile.cs` | `Mobile.SuppressMovementUpdate`: content may skip a step or turn update (0x77 to a beholder, 0x20 to the mobile itself) whose only news is position or facing |

**Client** — ClassicUO, branch `mordhuo`, 19 files:

| File | Role |
|---|---|
| `Game/Managers/MordhuoMovement.cs` | Hello and Welcome; prediction and reconciliation; drawing the player; Action and projectile packets; sending inputs; switching on Enter-to-chat and full frame rate when inactive |
| `Game/Managers/MordhuoRemoteMovement.cs` | Other players drawn from ObserverBatches, each behind its own cadence plus the measured jitter (70 ms at 30 Hz on a clean link), held still across a standing player's gaps, placed once per drawn frame |
| `Game/Managers/MordhuoPerf.cs` | `MORDHUO_PERF=1`: frames, update and draw time, socket backlog, snapshots, GC once a second to `mordhuo-perf-*.csv` beside the exe (§11) |
| `Game/Managers/MordhuoWater.cs`, `MordhuoOcean.cs` | Waves (4.43, WATER.md): the warped water tiles, the coast, depth, the randomizer, the settings file and `-water`, the live feed; the FFT ocean and its foam |
| *Stock files (waves):* `Game/GameObjects/Views/LandView.cs`, `StaticView.cs` | Ocean tiles and harbour water statics drawn by `MordhuoWater`; the sea floor under harbour water not drawn; statics below the water drawn as deep as it; the seam piece 0x1796 not drawn over moving water |
| `Game/Map/ChunkMesh.cs`, `Game/Scenes/GameScene.cs`, `GameSceneDrawingSorting.cs`, `Game/Managers/CommandManager.cs` | Wave water and what lies under it kept out of the chunk meshes (rebuilt when that changes); the per-frame waves; the view's margin for crests; `-water` |
| `ClassicUO.Renderer/Batcher2D.cs`, `ShaderHueTranslator.cs`, `shaders/IsometricWorld.fx` (`.fxc` rebuilt with the in-tree `fxc.exe`) | `DrawWarpedQuad` (four free corners, each with its own texture coordinate, normal and hue); shader mode `WATER` (land lighting rescaled, foam in the hue's spare channel) |
| `Game/Managers/MordhuoProjectiles.cs` | Thrown and dropped items drawn on the server's path, with a shadow |
| `Game/Managers/MordhuoInputFeed.cs` | The input feed for the monitoring panel |
| `Game/Managers/MordhuoPluginData.cs` | The UO folder handed to plugins (Razor): `Data/Plugins/uodata/`, the cliloc uncompressed (Razor's Ultima SDK can't read the BWT-compressed one clients ship from 7.0.x), every other file hard-linked to the install, else copied if 16 MB or less. Built on first use, rebuilt when the install changes; an install with nothing compressed is passed as it is |
| *Stock files:* `ClassicUO.Client.csproj` | Reference to `sim/` |
| `Game/GameObjects/Mobile.cs` | Motion-driven walk cycle, skid hold, backpedal, crouch, server-timed action poses (slowing, facing the aim, rooting), footsteps on stride frames |
| `Game/GameObjects/MobileAnimation.cs` | The pose override for body and equipment |
| `Game/GameObjects/PlayerMobile.cs` | Tile walking off while MORDHUO movement is active |
| `Game/Scenes/GameScene.cs` | Per-frame movement update; other players placed just before the world is drawn |
| `GameController.cs` | Perf-log hooks around update and draw |
| `Network/NetClient.cs` | A socket read takes up to 16 KB (was 4 KB), so a slow frame can't leave a crowd's traffic queued |
| `Network/Socket/TcpSocketWrapper.cs` | Perf-log hook on each read |
| `Game/Scenes/GameSceneInputHandler.cs` | Input sampling: mouse and WASD movement, aim and distance, combat keys (attacks, feint, parry tap, R, E, G, Space dodge); a bow or crossbow in hand keeps classic clicks; war-mode double clicks swallowed only over the world |
| `Game/World.cs` | Access to the effect manager (projectiles) |
| `Network/PacketHandlers.cs` | `0xFC` handler; walk replies ignored; `0x20` keeps appearance only; tracked mobiles' tile steps ignored |
| `Game/GameObjects/Views/GameEffectView.cs` | Effects on a mobile put their bright spot on its centre of mass |
| `ClassicUO.Assets/SkillsLoader.cs` | Only the first 49 skills (pre-UO:R) are loaded, so skill lists, character creation and macros show no later skills |
| `ClassicUO.Assets/ProfessionLoader.cs` | Professions naming a skill the shard lacks aren't offered; profession skill names matched without spaces |

**Shared** — `sim/Mordhuo.Sim`: `Fixed.cs` (fixed point, 1/2^20 tile), `Direction8.cs`,
`MovementParams.cs` (the `movement.json` values), `MovementState.cs` (state, input, bodies),
`MovementSim.cs` (the step, 30 or 60 Hz: `Fixed.TicksPerSecond`, set from `netcode.json` on the
server and from Welcome on the client), `Protocol.cs` (§5, 1.5), `Ballistics.cs` (shots and missiles against the
world's heights, 4.29), `DeckCarry.cs` (a boat's riders carried with its deck, 4.40), `BoatSim.cs` (a captained boat's steering, 4.41).

---

## 3. Findings — code survey, 2026-10-09

### Data set: why modern, not 1998 (2026-10-10)

The first setup used the 1998 data (client 1.25.32). ClassicUO and ModernUO are a proven pair on
modern Classic client data. On 1998 data they are off the tested path, and it showed at once:
the 1998 `GUMPIDX.MUL` holds 1,266 gumps, and none of the 19 that ClassicUO's login and
character-creation screens use (e.g. `0x0E14` background, `0x0E10` panels, `0x15A4` Next
button). Character creation came up black, with no Next button. Fixing such gaps one by one
would delay the movement work without advancing it. Pre-T2A rules come from the server either
way, so the project switched to modern data (`tools/gumpcheck.py` did the survey).

Settled for modern data: stock Felucca 7168×4096 (the 6144 change was reverted, `5d85b4dae`);
modern `tiledata.mul` (3,188,736 bytes); `Cliloc.enu` native to the set.

### Movement today

- **Client** (`Game/GameObjects/Mobile.cs` `ProcessSteps`): movement is a queue of whole-tile
  steps. Between tiles the sprite is drawn at an `sbyte` pixel `Offset` interpolated over the step
  time. That interpolation is where ClassicUO's smoother feel comes from — not 3D. Timing
  constants: `Game/Constants.cs`, `Game/Data/MovementSpeed.cs` (walk 400 ms/step, run 200).
- **Animation**: frames advance on a fixed 80 ms clock (`CHARACTER_ANIMATION_DELAY`). `ANIM.MUL`
  stores 5 directions per action, mirrored to 8. Equipment is drawn as layered animations per frame.
- **Server** (`Projects/Server/Mobiles/Mobile.cs` `Move`, `Network/MovementThrottle.cs`):
  discrete tile steps validated against a speed throttle.

### Combat today

`Mobile.CheckCombatTime` (timer) → `BaseWeapon.OnSwing` → `CheckHit` → `OnHit`. **Damage is
applied the instant the swing timer fires.** The swing animation (`SendSwing`) is purely cosmetic
and unconnected to any frame. Damage-on-frame (Directive 4) is entirely new work.

### Constraints carried by ModernUO itself

`repos/ModernUO/CLAUDE.md`: the engine (`Projects/Server/`) is not modified without explicit
request, and nothing is pushed or filed upstream without approval of the exact artifact. The
whole of MORDHUO was built in content code (`Projects/UOContent`), and the engine stayed untouched
until the netcode study (2026-10-14), when the Captain approved its first engine changes: traffic
counters and a hook to skip duplicate movement updates (code map, §2).

### Environment

The .NET 10 SDK (10.0.401) is installed system-wide (0.3). Python 3.14 with Pillow and tkinter
runs the tools and the panel.

---

## 4. Core Technique: 360-Degree Movement on 8-Facing Sprites

The original sprites exist in 8 facings. Movement does not need to be limited to them. As built
(Phase 2):

- **Position is hybrid** (Captain, 2026-10-09). The authoritative position, on server and client
  alike, is fixed point in 1/2^20 tile. The server **also** keeps the character's ordinary `X,Y,Z`
  tile, the one containing that position, and applies every tile crossing as an ordinary
  `Mobile.Move` step, so every system that keys on tiles (regions, sectors and range checks,
  spawning, AI, pathfinding, line of sight, spells, item drops) keeps working unchanged. Only
  movement, collision and combat geometry read the sub-tile part.
- **Velocity** may point anywhere through 360 degrees. Input sets intent; acceleration, braking,
  friction and turn friction (the skid on turns) change velocity over a fixed 30 Hz step, modelled
  on Unreal's character movement with Mordhau's numbers (§8.7).
- **Facing** is the nearest of the 8 sprite octants, with a 10° margin so diagonals don't flicker:
  velocity while moving, the cursor at rest, with WASD held or while attacking (§8.2).
- **Animation:** walk and run frames never run slower than UO's standard rate (the stride starts at
  once) and speed up above it; a skid holds the current frame; backpedalling plays the cycle
  backwards; the run sprite takes over at 1.4× walk speed. Footsteps play on the frames where a
  foot lands.
- **Collision:** each tile step is checked with the host's own walk rules (the server's
  `CheckMovement`, the client's pathfinder), with sliding along walls; other bodies are solid
  circles that motion bends around (4.2b).
- **Prediction:** the client runs the same simulation code, replays its unacknowledged inputs on
  each server snapshot, and draws other players 70 ms behind 30 Hz snapshots.
- **Precedent:** many isometric games pair 8- or 16-facing sprites with free movement (Diablo,
  Ultima VIII and others). The technique is proven; the work is in feel.

---

## 5. Plan

### Phase 0 — Setup *(done)*

| # | Task | Status |
|---|---|---|
| 0.1 | Clone ClassicUO, ModernUO, ClassicUOMoshu into `repos/` | ✅ 2026-10-09 |
| 0.2 | Copy data files into `uodata/` | ✅ 2026-10-09 |
| 0.2a | Copy `Cliloc.enu` from the Captain's own client install into `uodata/` | ✅ 2026-10-09 |
| 0.3 | .NET 10 SDK 10.0.401, installed system-wide by the Captain (`C:\Program Files\dotnet`) | ✅ 2026-10-09 |
| 0.4 | Local `mordhuo` branch in ClassicUO and ModernUO; all changes committed there, never pushed | ✅ 2026-10-09 |
| 0.5 | ModernUO built from source (`dotnet run --project Projects/BuildTool -- release win x64`; **not** `publish.cmd`, which downloads a prebuilt binary). Felucca 6144 for the 1998 data (`8b8e789ff`), reverted for modern data (`5d85b4dae`). Config below. Owner account created | ✅ 2026-10-10 |
| 0.6 | ClassicUO built (`dotnet build src/ClassicUO.Client -c Release` → `bin/Release/net10.0/cuo.exe`). `settings.json` written there | ✅ 2026-10-09 |
| 0.7 | Login smoke test: create a character, enter the world, move. First attempt on 1998 data failed at character creation (see §3), so the data set switched to modern. On modern data, movement was first refused (stale map files, see `uodata-stale/`). Passed on 2026-10-10. Known, cosmetic: the client console repeats FNA3D's `Scissor rect and viewport appear not to overlap` (`FNA3D_Driver_SDL.c:312`). Some draw call is clipped entirely off-screen, so it draws nothing; it can be silenced in the fork later | ✅ 2026-10-10 |
| 0.8 | **Test arena** in Lord British's throne room, Britain castle (Captain's choice; moved on 2026-10-11 to beside the Britain inn, the new-player spawn, at (1480, 1625): the throne room pieces were removed and its arena went with them). 11 self-restocking chests against the wall: swords and knives, axes, maces and staves, fencing and polearms, archery (500 arrows, 500 bolts), plate/chain/ringmail, bone and helms, studded and leather, shields, reagents (100 each) and a full spellbook, bandages (200) and potions (10 each). Code: `Projects/UOContent/Mordhuo/` (`236c12dfc`). Built in game with `[GenArena <north\|south\|east\|west>`: target the first chest's spot; the row runs that way. Re-running removes the old set first. Restocks 2 s after anything is taken, and on opening. Players can't store items in the chests; GameMaster and above can. Item list is pre-T2A by graphic: each item's art is present in `uodata1998/` (`tools/artcheck.py`). Scepter was excluded (AOS art). The 1998 art is the T2A beta CD's, so the Order and Chaos shields are the one uncertain pair | ✅ 2026-10-10: placed with `[GenArena east`; stocking and restocking tested by the Captain |
| 0.9 | **Training dummies** (`755f0be48`, `Mordhuo/TrainingDummy.cs`): after the chests, `[GenArena` asks for a second spot (Esc skips) and places a still dummy there and a swinging one 3 tiles along the row; re-running replaces them. Armored humans with a broadsword in war stance. They never fight back or die, heal fully 5 s after the last hit, and hitting one is never criminal (a notoriety rule, so the throne room's guards stay out). The swinging one turns to the nearest player within 3 tiles and plays its weapon's swing every 4 s, harmless until Phase 4 makes it a real attack. `[props` → `Swings` toggles it | ✅ Captain: "dummies working well". Since 4.2 the swinging dummy's strike is a real attack |

**Running the test shard**

- **Server — always in a visible terminal window** (Captain, 2026-10-10), console mirrored to
  `mordhuo/modernuo-run.log`:
  ```
  wt.exe -w -1 --title "MORDHUO server" -p "MSYS UCRT64" -- "<msys2>\usr\bin\env.exe" /usr/bin/bash -l -c "cd <mordhuo>/repos/ModernUO/Distribution && ./ModernUO.exe 2>&1 | tee <mordhuo>/modernuo-run.log"
  ```
  - Stop it with **one** Ctrl-C in that window. **ModernUO does not save on shutdown**
    (`Core.HandleClosed` only lets a save already being written finish), so a stop loses
    everything since the last autosave (5 minutes): `[save` first when it matters. Corrected
    2026-10-11; earlier notes here said Ctrl-C saved.
  - Not by injecting Ctrl-C from outside (`AttachConsole` + `GenerateConsoleCtrlEvent`): it
    reaches the whole console group (bash, `tee`).
  - **Never ask the Captain to stop the local server or the local client: stop either yourself,
    immediately, whenever a build needs it** (Captain, 2026-10-13: "just do it when needed so build can
    continue uninterrupted"; "for local, terminate either server or client as needed immediately
    without asking"). The local client: `Get-Process mordhuo | Stop-Process -Force` (PowerShell), then
    `deployclient/build.ps1 ... -Preserve`.
  - **The droplet is the opposite: ask before every server restart, and before anything that would
    restart players' clients** (Captain, 2026-10-13: other players may be on it).
    `taskkill //F //IM ModernUO.exe` (bash) ends it; `tee` and the window close with it. A hard
    stop loses only what came after the last autosave, which doesn't matter for now; avoid the
    autosave minutes (:00, :20, :40) so a save is never cut mid-write. Then rebuild and relaunch
    with the command above.
  - **Saves don't matter for now** (Captain, 2026-10-11, "until further notice"): restart the local
    server or the droplet whenever it keeps things moving, without waiting for or forcing a save.
  - **Restart whenever needed, even mid-test** (Captain's standing permission, 2026-10-10, for
    these early phases: "it's just us"). Just do it and say so; no waiting for a logout or a save.
  - Use `&&`, never `;`, inside the quoted command. `wt.exe` treats `;` as its own tab
    separator and launches the rest as a program (error `0x80070002`).
  - Never redirect its stdin. Redirected stdin makes ModernUO headless, and headless mode treats
    any console prompt as fatal (the first-run owner-account prompt among them).
- **Gotcha: Malwarebytes quarantines `ModernUO.exe` at the daily archive** (the dev machine, 2026-10-27 17:00:28 Pacific,
  "Malware.Ransom"; the desktop shortcut went with it). At midnight UTC the server saves, then reads the day's backups
  (342 files, 206 MB), compresses them into `Archives/Daily/*.tar.zst` and deletes the folders: a ransomware pattern
  to a behaviour scanner, worse after a day of many restarts. The shard is killed (its last log lines: the Stage
  folder's "access denied"). The Captain restored both and allowlisted `ModernUO.exe`. If it recurs, check the
  allowlist first; a rebuild replaces the exe, so if the allowlist matches the file's hash rather than its path, it may
  need adding again.
- **A restart doesn't rebuild:** the local shard runs whatever `Distribution` holds, so after server, sim
  or GTUO commits it needs the rebuild below (and `dotnet build GTUO/server/GTUO.csproj -c Release`,
  which writes `GTUO.dll` into `Distribution/Assemblies`) before a restart shows them; updating the droplet
  doesn't touch it (2026-10-23: the Captain restarted it after 4.28 went to the droplet and tried the old
  glance rule).
- **Server rebuild:** stop the server (it locks `Distribution`), then
  `dotnet run --project Projects/BuildTool/BuildTool.csproj -- release win x64` in
  `repos/ModernUO`. A compile check while it runs: `dotnet build Projects/UOContent/UOContent.csproj
  -c Release -p:OutDir=<mordhuo>/build-check/`.
- **Client rebuild:** `dotnet build src/ClassicUO.Client/ClassicUO.Client.csproj -c Release` in
  `repos/ClassicUO`. A running `cuo.exe` locks its files: check `tasklist` right before asking the
  Captain to close it; if it isn't running, just build (Captain, 2026-10-10).
- **Config changes that would be overridden:** a value already in `combat.json` or
  `movement.json` beats a new code default. When a default changes, edit the live file too.
- **Client:** `repos/ClassicUO/bin/Release/net10.0/cuo.exe`. Builds before 2026-10-11 read
  `settings.json` from the **current working directory**; since then the fork reads it, profiles
  and logs from **beside the exe** (`CUOEnviroment.ExecutablePath` = `AppContext.BaseDirectory`), so
  it can be started from anywhere. An invalid UO folder is looked up in EA's registry key, then the
  default install path, before the client gives up with a MORDHUO message.
- **Server config** (`Distribution/Configuration/`, untracked; only `modernuo.json` is git-ignored):
  - `modernuo.json`: data `../../../uodata` (relative to `Distribution`, which ModernUO makes its
    working directory at startup); listener `127.0.0.1:2593`; name MORDHUO;
    `clientData.clientVersion` 7.0.114.65. Set explicitly: `uodata/` holds no `client.exe` to
    detect it from, and map patching and multi loading depend on the version.
  - Owner account: the owner's own (created 2026-10-10). Staff characters always start in **Green
    Acres** (5445, 1153), a staff area east of the main map, with 100 in every stat and skill,
    blessed, in a staff robe. That's stock ModernUO (`CharacterCreation.GetStartLocation`). Player
    accounts get the city they chose.
  - Deliberate departures from the defaults:
    - `serverListing.autoDetect` False, `serverListing.address` 127.0.0.1. The default polls
      `api.ipify.org`, which is external contact (the no-external-contact rule).
    - `accountHandler.maxAccountsPerIP` 10, for several test players.
    - `clientVerification.enable` False.
    - `crashGuard.restartServer` False.
    - `stamina.enableMountStamina` False: mount stamina is a much later feature (era audit, 4.13).
  - Auto account creation is on: logging in with a new name creates a player account.
  - `expansion.json`: the stock `None` entry from `Data/expansions.json` (Felucca only).
- **Client config** (`bin/Release/net10.0/settings.json`): data `../../../../../uodata` (relative to
  the client's folder, which it must be started from anyway);
  `clientversion` 7.0.114.65; `lang` ENU; `127.0.0.1:2593`; encryption 0; no plugins; verdata
  off.

### Phase 1 — Research (Path A) *(findings 2026-10-10)*

| # | Item | Status |
|---|---|---|
| 1.1 | Client movement pipeline | ✅ Findings below |
| 1.2 | Animation pipeline | ✅ Findings below (`tools/animframes.py`) |
| 1.3 | Server movement and combat | ✅ Findings below |
| 1.4 | ClassicUOMoshu | ✅ Nothing usable; can be deleted |
| 1.5 | Protocol | ✅ Packet `0xFC` chosen |
| 1.6 | Mordhau pak reader: pull the real movement/stamina values from the local install (§8.7) | ✅ `tools/mordhaupak.py`; values in §8.7 |
| 1.7 | Captain's go/no-go on the Phase 2 design below | ✅ Go (2026-10-10) |

#### 1.1 Client movement (ClassicUO)

- **Input:** holding right mouse calls `MoveCharacterByMouseInput`
  (`Game/Scenes/GameSceneInputHandler.cs:39`). It takes the direction from screen centre to
  cursor, snapped to 8 ways by `GameCursor.GetMouseDirection`. Run if the cursor is ≥ 190 px
  out. Then it calls `PlayerMobile.Walk(direction, run)`.
- **`PlayerMobile.Walk`** (`Game/GameObjects/PlayerMobile.cs:523`):
  - checks the next tile with `Pathfinder.CanWalk`
  - queues a `Step` (max 5 unconfirmed)
  - sends packet `0x02` (direction, sequence, run)
  - re-arms after the step time: 400 ms walk, 200 ms run, half that mounted
- **Server replies:** `0x22` confirms, `0x21` denies and snaps the player back
  (`Game/Managers/WalkerManager.cs`).
- **Rendering:** `Mobile.ProcessSteps` (`Mobile.cs:696`) interpolates a pixel `Offset` across the
  step time. Screen position is `((X−Y)·22, (X+Y)·22 − Z·4)` plus `Offset`
  (`GameObject.cs:150`). **`Offset` is a float `Vector3`**, and the camera follows the player's
  `Offset` (`GameSceneDrawingSorting.cs:1200`). So **sub-tile rendering already works**: a
  continuous position becomes a tile `X,Y` plus a fractional `Offset`.
- **Depth sorting** is by tile: a mobile sits in its tile's object list (`AddToTile`). With
  sub-tile positions the mobile belongs to the tile containing its position. This is the same
  compromise ClassicUO already makes mid-step.
- **Tile assumptions to replace:** the 8-way snap; `Walk`'s step queue, sequence and timers;
  `ProcessSteps` interpolation; and `0x77`/`0x20` position updates for mobiles the new model
  drives.

#### 1.2 Animation (both data sets identical for humans)

- **Sprite sheets:** `ref/spritesheets/` holds only sheets, made by
  `python -I tools/animsheet.py uodata ref/spritesheets` (2× scale, frames numbered from 0).
  Stored direction 0 faces the viewer, 1 down-left, 2 left, 3 up-left, 4 away; the client
  mirrors 1–3 for the right-hand facings.
  - `poses-body400-dir0..4.png` (male) and `poses-body401-*` (female): a row per animation group,
    all 35, labelled with ClassicUO's names plus ModernUO's `WeaponAnimation` where one applies.
  - `attack-NN-<weapon>.png`: each swing group drawn with a weapon that natively uses it (katana,
    kryss, mace, quarterstaff, halberd, spear, bow, crossbow, wrestling), a row per direction.
  - `katana-in-every-swing.png`: the katana through all six melee swings (§8.8).

- **Frame counts, body 400** (`tools/animframes.py`):

  | Groups | Frames |
  |---|---|
  | all melee attacks (`AttackOnehanded`, `AttackUnarmed1/2`, `AttackTwohandedDown`/`Wide`/`Jab`), bow, crossbow, casts | **7** |
  | walk, run, war-mode walk | **10** |
  | `GetHit`, `Turn`, fidgets, emotes | 5 |
  | `Die1`/`Die2` | 6 |
  | `Stand`, `StandOnehandedAttack`, `StandTwohandedAttack` | 1 |

  The 1998 and modern data match exactly.
- **Weapon → group** (server, `BaseWeapon.PlaySwingAnimation`): `WeaponAnimation` enum
  `Slash1H`=9, `Pierce1H`=10, `Bash1H`=11, `Bash2H`=12, `Slash2H`=13, `Pierce2H`=14, bow 18,
  crossbow 19, wrestle 31. Sent as `Animate(action, 7 frames, once)`.
- **Timing today:** a server-sent animation advances one frame every
  **80 + 80·(interval+1) ms**: **160 ms** at interval 0, so a swing lasts ~1.12 s
  (`Mobile.cs:588–610`). Walk frames advance on the 80 ms base clock, tied to the step.
- **Equipment layers** share the body's frame index (`MobileView.cs:158`), so gear stays in
  sync whatever timing the body gets.
- **No block or parry group for humans.** (Creatures have BlockLeft/BlockRight.) The shield
  parry the Captain remembers is an **effect**: ModernUO plays `FixedEffect(0x37B9, 10, 16)` on
  the defender (`BaseWeapon.cs:1586`), a sparkle over an unchanged body pose. The `0x37B9` art
  is in the 1998 data.
- **Implication for Phase 3:** 7 frames have to carry windup, release and recovery. Per-frame
  durations can be any length in ms, so timing precision isn't the limit; visual granularity
  is. Mordhau's Longsword swing (550 + 525 + 700 ms = 1,775 ms) works out to ~250 ms per frame
  on average. A held heavy charge can freeze a windup frame.
- **Parry pose candidates:** hold an early attack frame (weapon raised); the one-frame
  `StandOnehanded`/`StandTwohandedAttack` stance; or `GetHit` for a failed parry. Add the
  `0x37B9` flash on success in every case.

#### 1.3 Server movement and combat (ModernUO)

- **Walk path:** packet `0x02` is registered in **content** (`UOContent/Network/Packets/
  IncomingMovementPackets.cs`) and goes to `MovementThrottle.ValidateAndQueueMovement`, then
  `Mobile.Move(dir)`.
- **`Mobile.Move`** (`Server/Mobiles/Mobile.cs:4323`, **virtual**):
  - if the direction differs from the current one, it only turns. A step therefore needs the
    facing set first.
  - otherwise `CanMove` checks the tile step (blocking, Z, diagonal corners)
  - updates the speed-timing bookkeeping and sends the `0x22` ack
  - `SetLocation` (regions, sectors)
  - sends `0x77` to observers
  - calls `OnMovement` on nearby mobiles and items (AI, traps), then `OnAfterMove`
- **Consequence: Phase 2 can be built in content code, without engine edits.** A content-level
  movement controller integrates the pixel position each tick. When the position crosses into
  a neighbouring tile, it sets the facing and calls the existing `Move`, so every tile-keyed
  system sees an ordinary step. This keeps `repos/ModernUO/CLAUDE.md`'s rule (no engine
  changes without explicit request) intact.
- **Combat today:** `Mobile.CheckCombatTime` polls every 10 ms. When `NextCombatTime` arrives
  and the target is in range, it calls `BaseWeapon.OnSwing`, which plays the swing animation
  and applies `CheckHit`/`OnHit` **at once**. The next swing waits `GetDelay`; pre-AOS that's
  **15000 / ((Stam + 100) × Speed)** seconds. Parry is `CheckParry`: a skill roll with a
  shield.
- **What replacing it touches:** NPC and creature AI (they fight through `Combatant` and the
  same `OnSwing`), skill gain (inside `CheckHit`), weapon abilities, spell disruption. **Phase 4
  plan:** players fight in the new model; NPCs stay on autoswing until they're converted
  deliberately.

#### 1.4 ClassicUOMoshu

Compared against our local ClassicUO clone. The merge base is upstream of 2026-03-23, and Moshu
has **20 commits of its own**: Vivox voice chat, NPC voice, high-resolution textures, a 3D
renderer. Its only movement change adapts the same 8-way tile walking to a perspective camera.
**Nothing to take.** `repos/ClassicUOMoshu/` can be deleted; nothing depends on it. It stays
until the Captain says so.

#### 1.5 Protocol

**Packet `0xFC`**, variable length, both directions, with a sub-opcode byte; unused by both
projects (`0xF0`/`0xF1` were avoided: ClassicUO/Razor and freeshard extensions use them).
Layout after `[0xFC][u16 length]`: `[u8 sub][payload]`, big-endian like the rest of UO.
Defined in `sim/Mordhuo.Sim/Protocol.cs`; version **6** since 2026-10-14 (Hello must match: a
protocol 5 client gets classic tile movement). Positions are in 1/2^20 tile, velocities per tick at
the server's rate (Welcome's ticks/s, 30 or 60).

| Sub | Direction | Payload |
|---|---|---|
| `0x00` Hello | client → server | `u16 version`. The server switches the client to MORDHUO movement |
| `0x01` MoveInput | client → server | `u16 seq, i16 dirX, i16 dirY, u8 flags (run, face aim, crouch, attacking, dodge, aim on a body), i16 aimX, i16 aimY, u16 aim distance (1/256 tile)`. One per client tick |
| `0x02` AttackPress | client → server | `u8 type` (strike, stab, overhead) |
| `0x03` AttackRelease | client → server | — (fires a charging strike) |
| `0x04` AttackFeint | client → server | — (Q) |
| `0x05` AttackParry | client → server | — (right-button tap) |
| `0x06` ShieldBlock | client → server | `u8 down` (the R key: held block or throw) |
| `0x07` DropHeld | client → server | — (G) |
| `0x80` Welcome | server → client | `u16 version, u8 ticks/s, u8 n, n × i32 movement params, i64 x, i64 y, i8 z, u8 facing, u32 tick` |
| `0x81` Snapshot | server → client | `u32 serial, u8 flags (teleport, moving, crouching), u16 ack, u32 tick, i64 x, i64 y, i8 z, i32 vx, i32 vy, u8 facing, u8 dodge ticks, u8 dodge cooldown, i16 dodge dirX, i16 dodge dirY`. To the owner and every MORDHUO observer, every tick |
| `0x82` Action | server → client | `u32 serial, u8 group (0xFF ends), u8 first frame, u8 last frame, u16 ms, u8 flags (slows, end-aligned, holds facing, roots)`. Each phase of an attack, parry, block, flinch, draw, fumble, stun or throw |
| `0x83` Projectile | server → client | `u32 id, u16 graphic, u16 hue, i64 x, i64 y, i32 height, i32 vx, i32 vy, i32 vz, i32 gravity, u8 bounces, u16 restitution ‰, u16 friction ‰, u8 flags (turned along its flight)` |
| `0x84` ProjectileEnd | server → client | `u32 id, i64 x, i64 y, u8 reason (ground, wall, body, blocked, expired: fades out)` |
| `0x85` Effect | server → client | `u16 graphic, u16 hue, i64 x, i64 y, i8 z, u8 duration (50 ms frames), u8 speed`: an animated effect drawn centred on an exact point (a spell cast at an empty spot) |
| `0x86` ObserverBatch | server → client | `u32 tick, u8 far cadence (ticks), u16 n`, then n × `u32 serial, u8 flags (bits 0-2 the snapshot flags, 3-5 facing, 6 far), u32 x, u32 y, i8 z, i16 vx, i16 vy` (positions in 1/4096 tile): the other players due an update this tick, at most one a tick (§11). Replaces observer `0x81`s |

Fields added later go on the end, so an older peer still reads its part.

#### Phase 2 design as proposed *(approved 1.7; as built it uses 1/2^20 tile and 30 Hz observer snapshots)*

- **Position:** fixed-point integers, **4,096 units per tile** (12-bit fraction). That's
  ~0.005 px; Felucca's 7,168 tiles × 4,096 = 29.4 M, well inside 32 bits. Integer maths keeps
  client prediction and server bit-identical (settles open question 2). The tile
  `X,Y` = position ≫ 12. Z comes from the tile walk check, and the client interpolates it
  visually.
- **Simulation:** fixed **30 Hz** tick, server-authoritative. Snapshots to observers at
  15–20 Hz, interpolated client-side. To tune.
- **Shared library:** one C# project (`net10.0`) holding the movement maths, referenced by both
  ClassicUO and ModernUO (§2). Proposed location: `mordhuo/sim/`, a git repository of its own.
- **Server:** the content-level controller described in 1.3, plus `0xFC` handlers registered
  in content.
- **Client:**
  - a controller replacing `PlayerMobile.Walk` while the new model is on
  - render as tile `X,Y` + `Offset` = fraction projected to pixels: `((fx−fy)·22, (fx+fy)·22)`
  - walk frames advanced by distance travelled, not by clock
  - 8-facing chosen from velocity, with hysteresis
  - remote mobiles interpolated from snapshots; their legacy `0x77` positions ignored
- **Collision:** a circle against tile walkability, evaluated with **the same rules as the
  server's `CanMove`**. Otherwise a tile step the client predicted could be refused.
- **Scope of the first slice:** the player character in the new model; everything else
  untouched. Then two players in the arena (Phase 2's goal).

### Phase 2 — Continuous movement *(done; 2.7–2.9 open)*

Goal: two characters in the arena, moving around each other.

| # | Item | Status |
|---|---|---|
| 2.1 | **Shared library** `sim/Mordhuo.Sim` (own git repo, LF pinned by `.gitattributes`): fixed-point state (1/2^20 tile, longs), 30 Hz step patterned on Unreal's character movement (ease-in, friction + braking, turn friction = skids), tile-by-tile collision via a host step provider with wall sliding, facing from velocity with 10° hysteresis, protocol constants. `Mordhuo.Sim.Check` prints the feel and checks determinism and walls | ✅ All checks pass |
| 2.2 | **Server** `UOContent/Mordhuo/Movement/` (`a4663c85e`): `0xFC` Hello → `MovementController`. One input per tick (two while catching up), tile crossings applied via `Mobile.Move`, resync on teleport, snapshots to the owner every tick and to other MORDHUO clients every second tick. Legacy `0x02` ignored for active players. Engine untouched | ✅ Deployed |
| 2.3 | **Client** (`e33cb55a5`): Hello at login; right mouse gives 360° input (no 8-way snap, 8 px dead zone, run at ≥ 190 px as in UO); prediction + reconciliation; drawn at tile + fractional `Offset`, interpolated between ticks; walk/run frames timed by speed; tile walking and `0x21`/`0x22` disabled while active | ✅ Built |
| 2.4 | **Captain's first feel test**: working. Walk frames froze on frame 1 (ClassicUO only cycles frames while tile steps are queued); fixed in `aac03e6b0` | ✅ 2026-10-10 |
| 2.5 | **Other players drawn from snapshots** (client `d169f7193`, server `3197c556b`, protocol v3): buffered and drawn 100 ms behind the server, interpolated, up to 3 ticks extrapolated; their `0x77` tile steps ignored while tracked; handed back to ClassicUO when snapshots stop. Snapshot flags carry "moving" (skid frame-hold) and "crouching". Fixed: a teleport on a tick observers skip lost its flag. Also: running pauses stamina regen (§8.5) | Fixed 2026-10-10 (`4939c28ee`, `e778fb2ff`): the Captain saw the other player jump 2–3 times a second; ClassicUO drops an inactive window to 5 FPS ("Reduce FPS when inactive", now switched off by MORDHUO). Observers now get snapshots every tick (30 Hz), drawn 70 ms behind |
| 2.6 | **Aim, WASD, chat toggle** (§8.2; sim `3480b30`, protocol v2): cursor aim in every input; facing from velocity while moving, the cursor at rest or with S/A/D held; backpedal 0.8, no sprint outside a 60° cone (`BackpedalModifier`, `SprintConeDegrees` in movement.json); backpedal plays the walk cycle backwards; Enter-to-chat forced on; left-click autorun off; server mirrors facing onto the mobile; client ignores position in `0x20` while active (it closed the bank box on every turn). Also fixed: idle fidgets playing mid-run | ✅ Captain: "feels GREAT", 2026-10-10 |
| 2.6b | **Animation and keys** (client `ba9993d60`): the stride starts at once on setting off (frames never slower than the standard 80 ms rate) and holds its frame through a skid to a stop; Shift sprint; Ctrl crouch. Then `4151d4539`: the run sprite takes over at 1.4× walk speed instead of 1.2×, since its footfalls outran the movement during the build-up | ✅ Captain 2026-10-10: stride, then the 1.4× handover ("that fixed it") |
| 2.7 | Smooth Z (stairs and slopes currently step in Z) | Pending |
| 2.8 | Test under artificial latency | Partly: load tests over the real internet, the dev machine to the droplet (§11); latency injection still to do |
| 2.9 | **Sparring bot**: a server-side NPC moved by the same movement controller, fed scripted inputs instead of a client's (circle, strafe, approach, retreat, skid). Shows remote drawing without a second client, and grows into the Phase 4 combat opponent | Proposed |

**Testing path** *(Captain, 2026-10-10)*: the server is reachable only from the dev machine (no firewall
opening, and the home connection blocks inbound), so real multi-user tests wait for an internet host, much
later. Until then, two `cuo.exe` instances on the dev machine (a second account is created by logging in
with a new name), and NPCs moved through the MORDHUO controller as the main opponents.

**Tuning without rebuilding:** the movement values live in
`repos/ModernUO/Distribution/Configuration/Mordhuo/movement.json` (fields and units:
`sim/Mordhuo.Sim/MovementParams.cs`). Edit the file, then type `[MovementReload` in game. The
server sends the new values to every connected client, which predicts with them immediately.

**Measured feel of the defaults** (`dotnet run --project sim/Mordhuo.Sim.Check`):

| Scenario | Result |
|---|---|
| Walk from rest to 95 % speed | 0.20 s, 0.31 tiles |
| Run from rest to 95 % speed | 1.00 s, 3.32 tiles |
| Stop from walk / from run | 0.13 s, 0.09-tile slide / 0.20 s, 0.35-tile slide |
| 90° turn at a run | 0.83 s, drifts 1.21 tiles in the old direction |

**Timing and netcode, as built** *(Captain asked how simultaneous simultaneous is)*:
- The server handles packets as they arrive, but everything that happens in the world (a loose, a
  release, a hit) happens on the 30 Hz movement tick. Ten archers whose releases reach the server
  within the same 33 ms all loose **on the same tick**, and their projectile packets go out together;
  the order within a tick changes nothing visible. Two releases a hair apart can land either side of
  a tick boundary: that 33 ms is the granularity of the whole simulation.
- Clients start drawing a projectile when its packet arrives, and draw other players 70 ms behind
  their snapshots. On a LAN (about 1 ms) everyone sees the same thing at practically the same time.
- **Online, latency shifts this:** your own swing or shot starts a round trip after the click; others'
  projectiles are drawn one-way latency late; other players are seen latency + 70 ms in the past, which
  matters for leading targets. The fixes when an internet host is near: timestamp actions and
  projectiles with the server tick so clients fast-forward to the true position; predict one's own
  attack start, draw and release locally; and possibly rewind targets by the attacker's latency when
  checking hits (lag compensation). A 60 Hz tick is possible (`Fixed.TicksPerSecond`) but costs CPU
  and snapshot bandwidth and isn't needed yet.

**Known gaps:**
- Z steps on stairs and slopes (2.7).
- Mounts aren't handled.
- Knockback, flinch slowdown and your own attack's start aren't predicted on the client: they
  arrive one round trip late (invisible on the dev machine; matters online, 2.8).
- The client always sends Hello. This build is for the MORDHUO server only.

### Phase 3 — Animation control layer

Largely built inside Phase 4, as it was needed:

- **Server-timed actions** (`0x82`): any frame range of any animation group over any duration,
  evenly spread or end-aligned, held until the next; body and equipment together. Attacks,
  parries, blocks, flinches, feints (played backwards) and throws all use it.
- **Per-swing frame segments:** windup, release (contact) and recovery frames for every swing
  group, read off the sprite sheets (§8.9); the strike's two-frame windup (4.1b).
- **Per-frame reach** during the release (`ReleaseReach`, 4.2c).
- **Debug overlay:** the monitoring panel, outside the game.

Still open: skill and gear scaling the timings within narrow bounds (Directive 5, with 4.4), and
per-weapon poses where the shared ones read badly (the kryss parry, for instance).

### Phase 4 — Realtime melee

Replace click-to-target autoswing. The full design — controls, attack phases, parry, stamina,
weapon mapping — is §8.

| # | Slice | Status |
|---|---|---|
| 4.1 | **Attacks** (server `f92955950`, client `adbba2ca1`, protocol v4). War mode: left press strikes, held past the windup it charges (to 1.5× damage over 0.8 s, fires on release or after 1.5 s); wheel up stabs, wheel down makes an overhead; Q feints. Windup → release → recovery run on the 30 Hz movement tick with each weapon's Mordhau timings, mapped onto the swing's frames (§8.9: 1H 9/10/11, 2H 13/14/12, fists 31). The release checks reach (weapon length + 40 cm body, 123 cm per tile) and arc (strike 110°, stab 35°, overhead 60°) toward the aim, in continuous space; the first target takes the weapon's own UO `OnHit` × charge. Attacking slows to 60 % of walk speed, no sprint, facing on the aim (locked once released). Each attack costs its Mordhau miss cost in stamina. Autoswing is off for realtime players. Values in `Configuration/Mordhuo/combat.json` (defaults from `tools/mordhauprofiles.py`), `[CombatReload` | ✅ Captain: "plays well", 2026-10-10 |
| 4.1b | **Strike windup** (`2f2401219`): two frames, end-aligned (frame 0 at the start, frame 1 exactly at the windup's end); a held strike freezes on frame 1 and the release carries the rest of the swing, so a charged release isn't a sudden jump *(Captain, 2026-10-10)*. Light strikes share it, since the press can't know whether it will be held. Stab and overhead unchanged | ✅ Captain: "great" |
| 4.2 | **Parry, flinch, knockback, miss recovery** (server `5661838e3`, client `da7d9852d`, protocol v5). One activity per combatant. **Parry:** a right-button tap (≤ 200 ms) in war mode raises a guard toward the aim for `ParryWindowMs` (300) after a 100 ms raise; it stops blows from outside the rear blind cone (90°) for the attacker's `StaminaDrain` less the defender weapon's `DrainNegation`; without that stamina the guard breaks and the blow lands. A parry that catches nothing lowers slowly and locks out parries and attacks for `ParryMissRecoveryMs` (450). A windup or charge can be feinted into a parry (feint cost). A parried attacker goes straight to recovery and is knocked back (450 cm/s); the defender holds the guard 200 ms. Pose: group 30 frame 1 (configurable; frame 0 held the kryss too high, Captain, `b0e26dd3b`; per-weapon poses may follow). **Flinch:** a hit cancels a windup, charge or parry (a release trades), plays GetHit (group 20) for 400 ms × the attack's modifier (1.11 strike, 1.22 stab), slows like an attack, and knocks back (325 cm/s). **Miss recovery:** a whiff adds 550 ms (stab 400). The swinging dummy's strike is now real. UO's random shield parry is off for realtime players | ✅ Parry "seems good"; blows land since the Blessed flag was cleared (4.2b) |
| 4.2b | **Fixes and bodies** (server `350b7bf18`, client `f7c98a632`, sim `e986565`). *No hits landed:* the Captain's staff character was Blessed, which refuses harm both ways (admin primer). Also added `ArmReachCm` (60), since reach measured from body centre fell short, and `DebugHits`, which logs every whiff with distance, angle and reason. **Solid bodies** *(Captain)*: living, visible mobiles are circles (`BodyRadius` 360 milli-tiles in movement.json); motion bends around them, so two players glide along each other's curve with no push; MORDHUO players may share a tile (shove rule exempt). **Blade danger band** *(Captain)*: only the outer half of the blade hurts (`BladeDangerFraction`). **Footsteps** *(Captain: they never matched)*: played on the stride frames where a foot lands, so they keep time at any speed; silent through a skid | ✅ Working |
| 4.2c | **Contact timing, glances, riposte, monitor** (server `3d607e9f7`). *(Captain: in 3D a swing in range only lands on contact.)* Each release frame has a reach share, `ReleaseReach` per swing group in combat.json: 0 while the weapon is high or behind, partial while it extends (shorter reach, a glancing blow at `GlanceDamageModifier` 0.6), 1 at full extension. Mordhau's files confirm both ideas: an early-release segment that can be flagged no-damage, and a `GlanceDamageModifier` (only Horde's ogre sets it, to 1.0, so the regular default, compiled into the game, reduces damage). **Riposte:** an attack started in the guard after a successful parry winds up 69 % faster (`RiposteWindupReduction`; derived from the ogre's riposte values, Captain's choice). **Monitoring panel:** `python -I tools/combatpanel.py` reads a local-only feed (127.0.0.1:2594, `TelemetryPort`) showing every combatant's state, a to-scale timeline of each activity (release frames, reach per tick, hit / parry / miss markers), an overhead view with reach wedges, and an event log in ms | ✅ Captain: "the panel is GREAT" |
| 4.2d | **Footsteps under poses** (client `01ff432da`): a swing or flinch pose hides the walk cycle, so a hidden walk cycle keeps time at the actual speed (no floor: the swing slowdown slows the steps) and sounds its foot-plant frames *(Captain)* | ✅ Captain: "footstep sounds seem good" |
| 4.2e | **Panel input strip, double-swing fix** (server `886618b97`, client `4a734ce1f`). The panel shows the MORDHUO keys and mouse buttons lit live, wheel notches, war mode and an open chat line, and flashes what each input produced (from the client's own feed, 127.0.0.1:2595). *Bug the Captain found:* after a landed blow the whole swing replayed with no contact, because the weapon's UO `OnHit` also played its classic swing (and hurt) animation, which the client queued behind the realtime action; realtime combatants now take swings and flinches from actions only. Note: a 0-damage HIT is UO's pre-AOS armor absorbing the blow (the panel says so); Mordhau damage tables are slice 4.4 | ✅ Fixed |
| 4.3a | **Morphs and chambers** (server `5582d6d59`) *(Captain, 2026-10-10)*. **Morph:** another attack input during a windup or charge turns the attack into that type (left click: strike, holdable; wheel: stab or overhead), keeping the windup's progress as a fraction (`MorphExtraMs` adds a delay if that's too strong), for `MorphStaminaCost` 7 (Mordhau's sheet). **Chamber:** a blow that reaches someone within `ChamberWindowMs` (now 120, see 4.3b) of starting their own windup, of the **same attack type** (standing in for Mordhau's mirrored direction; `ChamberSameType`) and from outside the rear blind cone, is blocked by that attack, which carries on; the attacker goes to recovery and is knocked back; costs the block drain; the parry flash in gold (`ChamberFlashHue`). The panel logs both and flashes MORPH | ⏳ Captain's test |
| 4.3b | **Clash, and Mordhau's windows** (server `6fc7cd435`, `d51b81f90`). From Mordhau's base attack motions (`BP_StrikeMotion`, `BP_StabMotion`): `ChamberWindow` 0.24 s counted from the windup start (the Captain confirmed it feels that way; Mordhau's added angle-matching is what makes it so hard), `ToChamberAttackAngleTolerance` 0.75, `MorphWindow` 0.15 s, `MaxMorphTotalTime` 0.425 s, `ClashAngle` 60°. **Since our attack types are far more readable than Mordhau's angles, timing carries the difficulty** *(Captain)*: chamber window 120 ms (half Mordhau's); **clash**, two releases starting within 40 ms of each other and each aimed within 30° of the other, cancels both (both recover, knocked back, white flash); otherwise they trade. Rarer than chambers, as in Mordhau. **A riposte clashes only with a riposte** (Mordhau Patch 17, found by the Captain). Morphs only in the first 150 ms of a windup | ⏳ Captain's test |
| 4.3c | **Combos** (server `58acb7b23`) *(Captain: Mordhau queues the next strike; a double click must not)*. Mordhau has `QueueWindow`, `QueueWindowHit`, `RecoveryQueueWindow`, `ComboWindupIncrease`, `ComboFeintWindow` (values compiled in, except ComboFeintWindow 0.075 s on the stab motion). Built: an attack input **during a release is queued** and commits you to it, starting the moment the release ends and skipping recovery; one in the first `RecoveryQueueWindowMs` (200, a guess) of **recovery starts at once**; inputs **during a windup are dropped** (or morph), so a quick double click, which lands inside the first windup, never queues a second blow. A combo winds up with the sheet's **Combo** time (longer than a fresh windup, e.g. longsword 725 vs 550 ms) and can only be feinted in its first 75 ms. Per attack: `CanCombo` (default on; for weapons or future alt modes that can't). **Morph fix** (`f6a64bdce`, *Captain: morphs weren't working*): Mordhau's `MorphWindow` 0.15 s is a **cutoff**, not a window from the windup start (150 ms from the start was all but impossible to hit). Morph any attack into either other one until 150 ms before release, or from a charge; the morphed attack takes 150–425 ms to release (`MaxMorphTotalTime`). Open: `ComboFeintWindow` (0.075 s) may be a cutoff the same way; it's applied as "first 75 ms of a combo" for now | ⏳ Combos and the morph fix untested |
| 4.3d | **NPCs fight in realtime against realtime players** (server `b00f905ec`) *(Captain: parry didn't work against an orc)*. An NPC's classic autoswing at a realtime player becomes a realtime attack of its weapon's natural type (pierce: stab, bash: overhead, else strike; fists for creatures), told by the NPC's own swing animation at the windup start; reach and arc are checked at release against the player's exact position, so it can be parried, chambered or dodged. NPC reach is at least 1.5 tiles (`NpcMinReachTiles`: tile centres, diagonal UO melee). A player's hit interrupts an NPC's windup. Creature damage stays UO's. NPC-vs-NPC fights stay classic. **Kept on for every NPC, GTUO's townsfolk included** (Captain, 2026-10-23, before the crowd tuning: "keep the new combat system on for NPCs - this has the benefit of accidental hits on multiple targets that help propagate riots"; it reverses that morning's word for classic swings, which was never built; GTUO.md Ruling 42, `tuning/PLAN.md` §6.0) | ⏳ Captain's test |
| 4.3e | **Shield wall (R key)** (server `167863e14`, client source committed) *(Captain: held block by holding R, the key)*. From Mordhau's shield blueprints: heater, kite and round allow a shield wall (`bAllowShieldWall`), the buckler doesn't; block negation heater 13, kite 12, round 10, buckler 14; drain clamp 4–50 (buckler 4–20); parry window bonus kite +50 ms, round +100 ms. Raise and recovery times, speed factor and drain factor are compiled into Mordhau. **Built:** R held in war mode with a wall-capable shield raises it over `ShieldWallRaiseMs` (1500, Captain) and holds it until R is let go; once up, every blow from outside the rear blind cone is blocked for the block drain (shield negation, clamp up to 50), movement slows like an attack, the shield turns with the cursor, regen pauses; an empty stamina pool breaks the guard and drops the shield. Carrying a shield, a tap parry uses the shield's negation and clamp, and kite and round shields widen the parry window. UO shields: Buckler → Buckler; Heater, Order, Chaos → Heater; metal and wooden kite → Kite; metal, bronze, wooden → Round (`Shields` in combat.json). Pose: group 30 frames 0–1 (`ShieldWallGroup`) | Superseded by 4.3f |
| 4.3f | **Held block and throwing** (server `a908f7a72`, client `5a911e7fc`) *(Captain)*. "Shield wall" renamed **held block** (a wall is a formation of several people). **Hold R** raises it over 1.5 s (letting go first cancels); **once locked it stays up, moving and turning with the cursor, until R is pressed once more**; it blocks every blow from outside the rear blind cone at Mordhau's shield drain and **wears the shield** (`ShieldBlockWearPerHit`; worn out, it breaks). **Attacking out of a held block is a riposte** and drops the block. **Throwing:** R with a buckler throws the buckler; with no shield, R throws the weapon in hand. A 600 ms windup (the overhead swing as a throwing motion), then the item flies from eye level (160 cm), 8° up, under real gravity (9.81 m/s² at 123 cm per tile), its speed solved so it lands at its range: **8 tiles for the lightest items, 4 for the heaviest**, by weight (1 to 16 stones). It stops at the first wall, the first body it passes below head height (a facing parry or held block stops it for 10 stamina), or the ground, and lies there. A thrown weapon deals its UO hit (`ThrowDamageFactor`), a buckler 3–8; both flinch. The client draws the same arc each frame, the item's art **tumbling at its height with a shadow** on the ground. All values in combat.json (`Throw*`, `ShieldBlock*`) | ✅ Held block working; throw "good". The tumble was dropped in 4.3g |
| 4.3g | **Drop and pick up; throw look** (server `68a86bbb4`, client `d0bb7e54c`, `b867e8e7b`) *(Captain)*. **G** drops the item in hand: it leaves at waist height with a little momentum toward the cursor and a random sideways nudge, bounces twice (restitution 0.35, friction 0.55) and settles (`Drop*` in combat.json). **E** picks up the item under the cursor into the backpack through UO's own pickup (kept pixel-precise on purpose). Thrown items no longer tumble: upright, straight toward the aim, on a plain arc, with a black multiplied shadow. The client steps the server's integration tick by tick, bounces included, so the drawn path matches where the item settles | ✅ Captain: "love it all" |
| 4.3h | **Throws land at the cursor; reach** (server `e5268d856`, client `7246e0ab6`) *(Captain)*. Every input now carries the cursor's distance (1/256 tile, appended to MoveInput). A throw tracks direction and distance through its windup and, **at the release, is solved to land at the cursor**, capped by the item's range (8 to 4 tiles by weight; at least `ThrowMinRangeTiles` 1); a cursor beyond range throws as far as it can in that direction; once thrown it can't be steered, so **moving targets must be led**. **Reach:** realtime players, staff included, lift ground items only within `PickupRangeTiles` (1, half UO's 2) and open containers within UO's 2 tiles (staff otherwise skip both checks) | ✅ Captain: "throw is good". Pickup reach then widened 25 %, measured continuously from the exact position: 1.75 tiles (`674f808e4`) |
| 4.3i | **Practice arenas; dummies and guards** (server, 2026-10-10) *(Captain: with a player character, guards went for the dummies when they struck)*. A dummy's blow on an innocent counted as a crime by the dummy, and town guards hunt criminals: dummies' strikes are now never criminal (`IsHarmfulCriminal`). Then *(Captain: allow crime with no penalty and no guards around the GenArena pieces, wherever a GM drops them, for as long as any piece remains)*: **`MordhuoArena`** keeps a region (priority above towns, no parent, so a town's guards don't reach inside) around every cluster of chests and dummies, `ArenaRadiusTiles` (10) beyond the outermost piece; pieces within two radii share one arena. It follows the pieces (placed, moved, loaded, deleted) and vanishes with the last one. Inside: players and their corpses show grey to each other (no criminal flag, no murder counts, looting free), and any other crime is ignored (`PlayerMobile.CriminalAction`). Entering and leaving say so; the console logs each arena's bounds (the throne room's: (1315, 1614) + 31 × 26) | ⏳ Captain's test |
| 4.4 | Damage from Mordhau's tables (armor tier × hit location), skill and gear within narrow bounds (Directive 5); the armor speed rule (§8.7) | Pending |
| 4.5 | **Shove** (sim `6cf6769`, server `b80208856`, client `61f67f432`) *(Captain, 2026-10-17: F, not E; it puts people down)*. **F on foot**, war or peace mode (F in the saddle still couches): a two-handed push toward the cursor on the Wrestle swing (group 31, frames 0–3 over `ShoveWindupMs` 250, back over `ShoveRecoveryMs` 450), for `ShoveStaminaCost` 10. At the windup's end the nearest person within `ShoveReachTiles` 1.1 (centre to centre) and `ShoveConeDegrees` 90 of the aim **goes down** (4.21), falling nearly where they stood (`ShoveKnockbackCmPerSecond` 40, a tenth of the first 400: Captain, 2026-10-17; server `a88083fbf`). **Not a blow:** no damage, not parried or blocked, not a harmful act (no criminal flag). Riders, and creatures that aren't people (the target's body must be human, or a training dummy), stand firm; no shove from the saddle. Allowed idle, in a recovery or after a parry. Our own invention: Mordhau's kick has no timings in our dumps, so the numbers are first guesses for play to settle. Panel: `shove`, `shoved`, `shovemiss` events | Built ⏳ Captain's test |
| 4.6 | **Blade traces** from the sprites: a real blade segment swept frame by frame instead of an arc (§8.3a). **The target rule** *(Captain, 2026-10-11)*: if the weapon's tip (its outer third) touches a pixel of an enemy, it hits: during the windup a glancing blow, during the release full damage. Until then, `ReleaseSweep` (4.14) approximates it on the ground plane | Proposed |
| 4.7 | **Aimed archery and magery** *(Captain, 2026-10-11; the next big task)*. Classic UO picks a target by clicking it, and the hit is decided before the animation starts, so arrows and spells home in perfectly. Instead, **like the buckler throw: aim at wherever the cursor is, and the hit happens only if the flying arrow or spell actually collides with someone**, so archers and mages must lead their targets, which UO never asked of them. Building blocks exist: the throw's ballistics, collision with bodies and walls, and drawing on every client (`MordhuoThrow`, `0x83`/`0x84`). **Rulings (Captain, 2026-10-11):** a fast arc with drop; harmful spells aimed, helpful ones targeted; held shields and parries stop arrows (parries not spells); **skill affects damage only** (aim is exact, no spread). **Archery built** (server `1d9ad518a`, client `f9a017697`): with a bow or crossbow, any attack input **draws** (`Ranged` profiles in combat.json: draw 900 / 1100 / 1400 ms for bow / crossbow / heavy crossbow, then release 150 ms and recovery 500 / 700 / 900; animation 18 frames 0–4 drawn, 5 release; 19 frames 0–3 shouldered, 4–5 release, judged on the sheets); holding the button keeps it at full draw while aiming (pose refreshed like the held block), letting go looses it; Q lets a draw down for free; a hit interrupts it; drawing slows like an attack and pauses regen; it needs an arrow or bolt in the pack and uses one per shot. The **shot** leaves from `ShotLaunchHeightCm` 165 (head height) at the bow's speed (15 / 20 / 22 tiles/s), its angle solved to cross `ShotAimHeightCm` 110 (chest) at the cursor, capped at `ShotMaxRangeTiles` 12 (about 2° up at 6 tiles, 10° at 12), and flies on past until it meets a wall or anything impassable at its height, a body (tested along each tick's path, since a fast arrow covers most of a tile per tick), or the ground; gone after `ShotMaxFlightMs`. **No hit roll:** the first body reached takes the bow's own UO hit (damage scales with Archery as in UO); a held shield or parry facing it stops it for `ThrownBlockDrain`; a shot that finds only the ground or a wall leaves its arrow there `ShotRecoverChance` 35 % of the time. Clients draw arrows turned along their flight, with a ground shadow. Thrown items got the same path test and obstacle stop. NPC archers still shoot classically (AI, 4b). **Fixes after the first test** (server `a8d9fc87e`, client `15d91a140`): a shot that left its arrow on the ground crashed the server (the arrow was made by reflection, and `Arrow`/`Bolt` have no parameterless constructor; now the bow's own `Ammo`). Arrows seemed to fly over close enemies: the cursor's *ground* point under a clicked torso lies beyond the target and off to the side on an isometric screen, so shots passed beside them; shots leave from head height (Captain). **Aiming** (sim `658d3fa`, server `eb5403b9f`, client `c007c444a`; replaces a 40 px chest shift that misaimed every click not on a body, flipping close aims behind the player): **the cursor on a mobile** (ClassicUO's pixel-precise hover) aims at where that mobile is drawn standing, and the input's `AimBody` flag makes the shot go for **centre mass** (`ShotAimHeightCm`); **the cursor on the ground** aims at that ground point and the shot is solved to **land there** (from 0.5 tile out), so a click near one's feet drops an arrow at one's feet, and anyone standing in the path is still hit on the way down. The same aim drives facing and throws. **Magery built** (server `f36021d48`, `6e0bb934f`) *(Captain, 2026-10-11)*. **Casting** slows like a swing but lets the caster move (`Spell.BlocksMovement` off for realtime casters; a casting pose, group 16 frames 0–6 over the cast time, replaces UO's hand animation). **Q breaks a cast off**: past 25 %, 50 % or 75 % of the cast time each reagent is lost with that chance (nothing in between); a finished cast is locked in and succeeds or fizzles as in UO. **Targeting** (every spell at a mobile, harmful or helpful; `SpellTarget<Mobile>` lets a realtime caster click any tile): the **character clicked**, or **whoever stood on the clicked tile at that moment**, takes the spell; **nobody** there and the effect plays on the tile (each spell's own visual, from its code; Explosion still after its 2.5 s), the cost is paid, nobody is touched. Walking onto the tile afterwards changes nothing. **Missiles** (Magic Arrow, Fireball, Energy Bolt): paid or fizzled at the click, then fly **level at chest height** (`SpellFlightHeightCm` 110) toward the click, never dropping, and vanish at UO's 12-tile spell range (`SpellMissileRangeTiles`), so a mage can aim with the cursor close by, unlike an archer; speeds 11 / 9 / 14 tiles/s (`SpellMissileSpeeds`); the first body reached takes the spell, already paid (`Spell.MordhuoPrepaid`; the spell's own homing missile and delayed damage are switched off when aimed); a held shield stops a missile, a parry doesn't. **No range on a missile's click** *(Captain)*: it fires toward wherever it's clicked, a tile or a character however far (no range or sight check on its cursor), since its own 12-tile reach limits it; buffs, heals and the Direct spells keep UO's range and abort beyond it. At the end of its reach a missile **fades out** over 0.5 s along its path (`ProjectileEnd` reason expired) instead of vanishing. **Fixes after the first test:** empty-tile effects are **centred on the exact clicked point**: UO's location effects stand on their tile, their centre well above the click, so the server sends its own `Effect` (`0x85`) at the point the caster's aim gave at that moment (if on the clicked tile, else the tile's centre) and the client draws it animated, centred there (Lightning keeps UO's bolt); on a character, UO's own effect is drawn **centred on their centre of mass** (`GameEffectView`: any effect following a mobile, spells and the parry, chamber and clash flashes alike, 34 px above the drawn feet instead of standing on the tile, which put it about the head; client `d288d032f`). **Bright-spot anchoring** (client `3568537f4`, *Captain: centred on the art's bright spot*): an effect's art isn't centred on its glow, and its frames differ in size, so each effect gets an anchor once: the brightness-weighted centre (weight = brightness to the 6th) of its art over all its frames, measured from each frame's bottom centre, where UO lines an animation's frames up; every frame is drawn with that anchor on the point (the clicked point, or the centre of mass). Flame Strike's column (0x3709) stands on the point instead, since its bright part climbs as it grows. Checked on the art: `ref/spritesheets/effect-anchors.png`; Protection and Reactive Armor, which target a character before AOS, had no empty-tile effect; drawing a bow and starting a throw now reveal a hidden player, as swings and casting do. *Invisibility and staff:* UO never reveals staff (neither moving, `Mobile.OnMove`, nor casting or attacking, `RevealingAction`, unhides anyone above player level), so a hidden GM stays hidden and, being unseen, can't be targeted or struck; a player is revealed by the first step, a cast or an attack. Magery and Magic Resist keep UO's damage, fizzle and resist rolls (skill decides how hard, aim whether it connects). Area, field, travel, summoning and self spells keep UO's targeting. NPC casters still cast classically (4b) | Archery ✅ Captain ("working well"); magery built ⏳ Captain's test |
| 4.8 | **Dodge** *(retired 2026-10-27: replaced by the jump, 4.37)* *(Captain, 2026-10-10: Mordhau's dodge)*: **Space while holding a WASD key** makes a quick slide of about 1 tile in that key's screen direction, costing stamina at Mordhau's values. Values to start from: `DodgeDuration` 0.375 s and `DodgeCooldown` 0.15 s (`BP_MordhauCharacter`, §8.7). The dodge stamina cost isn't in our dumps yet: look for it in the pak (character or a dodge ability blueprint), or measure it in Mordhau as with the other stamina values. **Movement only** *(Captain)*: no invulnerability and no change to the body; it avoids a blow only by actually getting out of reach or out of the arc in time. Open: whether a dodge can start mid-attack. Needs a sim change (an impulse with its own decay, predicted on the client) and a pose (a crouch or step frame). NPCs use it too (4b) | Built (sim `6b69123`, server `79f009eec`, client `65b70a965`): Space on the press with a WASD key held, war mode, dodges along the keys' direction (the mouse doesn't steer it). The sim bursts at twice the average speed and slows evenly: **1.00 tile in 0.367 s (11 ticks), peak 5 tiles/s, cooldown 0.17 s**; walls and bodies still stop it; input doesn't steer mid-dodge. `DodgeDistance`, `DodgeMs`, `DodgeCooldownMs`, `DodgeStaminaCost` (10, Mordhau's jump cost standing in: the dodge cost is compiled into Mordhau; `BP_DodgePerk`'s `Cost` 12 is the perk's loadout points) in movement.json, sent to clients. Server refuses it mid-attack, parry, block, throw, feint or flinch (allowed idle and in recoveries) or without the stamina; snapshots carry the dodge state for exact replay; a starved input never re-dodges. No pose of its own yet (the walk/run cycle plays at the dodge's speed). Panel: Space key, DODGE ⏳ Captain's test |
| 4.9 | **No parry empty-handed** *(Captain)*: fists punch only; a parry needs a weapon or shield in hand. Same rule for creatures (4b) | Built (server `bc1744663`): a right tap with empty hands does nothing ⏳ Captain's test |
| 4.10 | **Mordhau's three punches** *(Captain: would make fisticuffs really fun)*. Mordhau has a regular strike, an overhand (close to the strike) and a straight punch (a jab, like a stab). Wanted mapping, as for weapons: **left click: strike punch; wheel down: overhand; wheel up: straight punch**. Today all fists use group 31 (Wrestle). To check on the sprite sheets (`ref/spritesheets/attack-*`): whether the bare-handed body reads as punches in the 1H swing groups, e.g. 9 Slash1H as a hook, 11 Bash1H as an overhand, 10 Pierce1H as a jab, with 31 as a further candidate for the strike. If they read well, fists become a profile with three attack types like any weapon. Timings: look for Mordhau's fists blueprint in the pak (fists aren't in the weapon sheet). **Fist block** *(Captain)*: a **block, not a parry**, so 4.9 still stands. Held, it **stops punches only**; weapon blows go through. A blocked punch knocks the puncher back, as a blow on a held shield does: more like hitting a wall than being parried. **Hold R** with empty hands (R has nothing to throw then; it mirrors R's held block with a shield). It comes up **fast, over two frames** (empty hands are quicker than the shield's 1.5 s raise), then holds while R is down. Pose frames and the drain per blocked punch from the sheets and the pak. **A deliberate deviation from Mordhau's inputs** (Mordhau holds right click), forced by mouse-based movement, which stays: right click moves and parries | Built (server `572e8c787`): bare-handed strike = 31 (a swinging punch), overhead = 11 (overhand), stab = 14 (straight punch), judged on the new `ref/spritesheets/swings-fists.png` (10 barely extends, 9 isn't a punch); `FistStrikeGroup`/`FistOverheadGroup`/`FistStabGroup`. Timings from Mordhau's `BP_FistsWeapon`: strike windup 0.475 s, release 0.45, miss cost 9; stab 0.45 / 0.325 / 5; combo +0.175; `bIsParryHeld` (Mordhau's fists hold their guard). **Fist block:** R with empty hands, raised over `FistBlockRaiseMs` 150 on group 30 frames 0–1, held while R is down, stops punches only, drains like a block (no shield wear) ⏳ Captain's test |
| 4.11 | **Blocks and solid obstacles stop a swing** *(Captain, 2026-10-10; build together with the fist block)*. *As built:* a blow on a held shield goes through the parry path (`TryParry` → shield wear): the attacker drops to recovery and gets the parry knockback (450 cm/s; knockbacks exist for parries and flinches since 4.2, but may be too subtle to notice, and the client doesn't predict them). *Wanted:* a distinct **blocked** outcome for held shields and fist blocks: the swing **bounces off as if it hit a wall** (the swing stops, the attacker is knocked back, a clang), with no parry flash. Whether the defender still gets a riposte out of a held block (4.3f) stays as it is unless changed. **World obstacles too, as in Mordhau:** a release whose blade meets a wall, tree or other solid static (line of sight along the swing at the frame's reach) stops there, bounces back and goes to recovery. Today such a swing only costs half the miss stamina (`WorldMissStaminaFactor`) and carries on. Obstacles become part of the fight: fighting beside a wall or among trees constrains wide strikes and favours stabs. Precise per-frame blade paths come with 4.6 (blade traces); a first version can test the arc's sweep against statics in reach. Tune the knockback strength so it reads clearly | Built (server `bc1744663`): **blocked** outcome (`TryBlock`/`OnBlocked`): swing stops, attacker to recovery, knocked back at `KnockbackBlockCmPerSecond` 650, `BlockSound` (sword1.wav) or `FistBlockSound` (hit10.wav), no flash; the block stays up. **Obstacles:** each release tick with reach, line of sight to points across the arc at that reach (5 for a strike, 3 otherwise); a blocked point stops the swing: `WorldHitSound` (sword7.wav), recovery + miss recovery, the wall stamina share, recoil at `KnockbackWorldCmPerSecond` 250, queued combo lost. Panel: BLOCKED / STRUCK WALL / FIST BLOCK ⏳ Captain's test |
| 4.12 | **Fixes from the Captain's test** (server `726d55832`, client `773dcda40`, 2026-10-10). **Held block dropping by itself:** the client drops any pose 3 s after its action ends (so a lost end can't freeze anyone), so 4.5 s after raising, the shield looked lowered and stopped slowing the client while the server still held it, and blows kept bouncing off "a carried shield". A held block now re-sends its held frame every second. What lowers it *(Captain, 2026-10-11)*: **R**, **a punch** (knocks a shield aside, like Mordhau's kick), **a blow from behind that gets past it** (it flinches and breaks the guard), a guard broken for lack of stamina, or the shield breaking. **Not a shove** (4.5, our own invention, deliberately kept out of it). **Obstacles by impassability:** pillars blocked walking but not swings (they don't block line of sight); a swing now stops on anything impassable at body height (z+2 to z+16) on tiles along rays across its arc out to the frame's reach: statics and multis, items, land. **Trees** (Lumberjacking's tree tiles) play its chop (`TreeHitSound` 0x13E), a hook for realtime Lumberjacking later. `DebugHits` logs each obstacle struck (tile, name). **Bows and crossbows:** classic archery for now (realtime archery is TBD): no melee input or parry with them on the client and server, autoswing works, a classic shot keeps its animation, and an NPC archer's shot at a realtime player stays classic. **Pre-UOR:** see Directive 2. **Arena:** the reagent chest also stocks a full spellbook (appears on the next open) | ⏳ Captain's test |
| 4.12b | **Disarm and stun, Mordhau's** (sim `7be0c07`, server `cc85d85b9`, client `fea15b378`) *(Captain: Mordhau's mechanics, not UO's features of the same names)*. A blow (swung or thrown) landing on a realtime player with **0 stamina disarms**: the weapon in hand (never the shield) flies out in a random direction and settles about a tile away (`DisarmSpeedTilesPerSecond` 1.0, the drop's bounces and friction). A guard broken for lack of stamina leaves you at 0, so the blow that gets through disarms. A **punch at 0 stamina also stuns** for `StunMs` 2500: a slow hit reaction, `*stunned*` overhead, no moving (new `ActionRoots` action flag, so the client doesn't predict movement) or acting; further blows don't end it early. **Shields** *(Captain, 2026-10-11)*: the weapon goes first; with only a shield left, a further blow at 0 stamina knocks the shield off too, but only while it's in use (held up, just lowered, or parrying); a shield merely carried stays on. A shield can be held indefinitely: its costs are the slowdown, the drain per blocked blow, and **no stamina regen while it's up** (the Captain confirmed Mordhau freezes regen during a held block), so holding it runs you toward the disarm (server `42a69c8bf`) | ⏳ Captain's test |
| 4.12c | **Spells in war mode** (client `957ca3faf`) *(Captain: a spell icon only cast in peace mode)*: the scene sees double clicks before gumps, and the war-mode swallow (meant to stop autoswing requests on the world) returned "handled" everywhere, so spell icons, containers and the paperdoll ignored double clicks in war mode. It now swallows only over the world | ⏳ Captain's test |
| 4.12d | **Arrows from the bow; no autofire; fumbles** (server `8e4d99444`, client `530bcb820`) *(Captain, 2026-10-11)*. **Placement:** stock ClassicUO effects turn about the art's top-left corner, and our projectile offset added 22 px across, so a turned arrow wandered around its true position at most angles; projectiles are now drawn by `MordhuoProjectileEffect.Draw`, art centred on the flight point and turned about its centre (thrown items too). **Autofire:** `BaseRanged.OnSwing` fired its classic shot before `BaseWeapon`'s realtime guard, so a realtime archer with a combatant (an aggressed dummy) kept shooting at it on the swing timer; guarded. **Fumbles:** a bow clicked before its recovery ends, or any attack or draw tried with **0 stamina**, plays two frames and back over `FumbleMs` 600, slowing and tying the fighter up (at least until the recovery it cut into would have ended); at 0 stamina it also restarts the regen delay, as a whiff does (stamina is required to use any weapon). Panel: NOT READY / EXHAUSTED | ⏳ Captain's test |
| 4.14 | **`ReleaseSweep`: weapons move through the release; stop on hit** (server `6e0bb934f`) *(Captain: the spear struck sooner than Mordhau's numbers; each hit was decided by animation frame, and the stab's first release frame already had 85 % reach, so anyone in range was struck on the release's first tick)*. With `ReleaseSweep` on (one switch in combat.json; off restores the per-frame `ReleaseReach` shares): a **stab's tip reaches out** from `StabStartShare` 35 % of full reach to all of it by `StabExtendFraction` 60 % of the release, so a near target is struck early and a far one late; a **strike's blade sweeps** its 110° arc from the attacker's right to left over `StrikeSweepFraction` 80 % of the release, striking each target as it passes their angle (their body's width included); an **overhead** strikes between `OverheadHitStart` 25 % and `OverheadHitEnd` 75 % of the release. Contact in the release is full damage (no glancing by frame any more). Obstacles are checked where the blade is, the same way. **Only the outer third** of the blade hurts (`BladeDangerFraction` 1/3, was 1/2). **Stop on hit** (Mordhau `bStopOnHit`, read from each weapon blueprint's primary attacks): maces, hammers, staves and the Eveningstar and Maul's strikes, and the axes' stabs, stop on what they hit; blades slice on through. On contact the swing **rewinds from that frame** over what was left of the release plus the recovery, so the timings are unchanged; the attacker isn't slowed for the rest of the release. `StopOnHit` per attack in the profiles (profile version 3 filled it in) | ⏳ Captain's test |
| 4.13 | **Era audit** *(follow-up)*: sweep UOContent for UO:R-and-later behaviour not gated on `Core.UOR` (or `Core.T2A`), as the polearm concussion wasn't. **Round 1** (server, 2026-10-11): systems switched only by feature flags or settings, which ignore the expansion: **bulk order deeds** (about 2001) and **passive Detect Hidden** (much later) now gated on UO:R in `ContentFeatureFlags` (every use reads the flag); **veteran rewards** and their skill cap bonus gated in `RewardSystem.OnLogin`. Left as they are, for the Captain's ruling: the **bounty system** (`murderSystem.bountiesEnabled`), **mount stamina** (`stamina.enableMountStamina`). Still to sweep: content gated only on `!Core.AOS` that is really UO:R-era. **Round 2** (client `26a438b88`, *Captain: Necromancy on the skill list*): the server's skill table (`Data/skills.json`) keeps all 58 skills, since content reads AOS skills even pre-AOS (UO's parry check reads Bushido) and a shorter table would crash it; the **client** now loads only the **first 49** (Alchemy to Mining, then Meditation, Stealth, Remove Trap), so Necromancy, Focus, Chivalry, Bushido, Ninjitsu, Spellweaving, Mysticism, Imbuing and Throwing vanish from the skill list, character creation and macros (server skill updates beyond the list are bounds-checked and ignored). **Professions** naming a skill the shard lacks (Samurai, Ninja, Paladin, Necromancer) aren't offered; the profession file's skill names are now matched without spaces, so Mage's "Evaluate Intelligence" applies (it silently never did). Checked and left: NPC vendor resale of sold items (classic behaviour). **Rulings (Captain, 2026-10-11):** Meditation, Stealth and Remove Trap stay (the 49); the bounty system stays; **mount stamina off** (`stamina.enableMountStamina` False, here and in the installer's config template); commodity deeds stay. **Round 3** (2026-10-11): the era comments and `Core.UOR` gates in UOContent: ModernUO already gates the weapon special moves, coloured-armour bonuses, the lumberjacking damage bonus, several spells' UO:R variants (Protection, Arch Protection, Magic Reflect), fishing, tools and some creatures on UO:R, and instrument quality on LBR. Two mechanics use their **UO:R form in every pre-AOS era**, with no older form coded: **Magery's skill ranges** per circle ("the correct algorithm for UOR/UOML"; an older formula, 100/7 skill per circle, sits commented out above it), and **Reactive Armor** (UO:R's damage-absorption pool; it may originally have reflected damage). Left as they are pending the Captain's ruling. Still open: items and craft recipes introduced with UO:R | Rounds 1–3 done |
| 4.15 | **TODO pass** (2026-10-13; server `5880b27f4`, `b97bce95b`, client `dc38ba277`, `75150a4a6`, sim `38a9bfe`) *(Captain's TODO.md, items 1-20)*. **Parry:** a raised parry **holds while a blow is on its way** (`ParryHoldsAgainstWindups`, `ParryMaxHoldMs` 1500): while someone in reach winds up, charges or releases at the defender from outside the blind cone, the guard stays up until that blow lands or is abandoned, so a parry anywhere in an incoming windup succeeds whatever the weapon; with nothing coming it lowers after `ParryWindowMs` as before, so a feint still baits it into the miss lockout. A parry may now be raised **during a recovery or a feint** (free) and **out of any windup or charge**, combos included (feint cost, or what stamina is left): only the release is committed. **Morph:** the new swing is drawn from its first frame over the time left to the release. **Combo buffer:** an attack pressed later in a recovery than `RecoveryQueueWindowMs` is held and starts as a fresh attack (ordinary windup) when the recovery ends; a combo queued into a release that is parried or blocked is lost. **Stamina:** regen waits 1.5 s after anything that touched it, running included (`StaminaRegenDelayMs`, `SprintRegenDelayMs`), and **damage restarts the wait** even mid-regen. **Riders:** a swing neither slows a mount nor holds it to the sprint cone; a hit (blow, missile, spell; not poison ticks) checks it to the mount's walk; from the walk, the gallop builds on an ease-in-out over `MountSprintMs` (2000; movement.json); a mount's walk no longer counts as running, so stamina regenerates. **Pickup:** `PickupRangeTiles` 2.75 (UO's 2-tile grid check reaches 2 to 2.83); in war mode a left **drag** on a ground item picks it up (a quick click still strikes; held still 150 ms it becomes the strike). **The stamina twitch** (TODO 20): ClassicUO's walk check treats every character as an obstacle on Felucca below full stamina, the player's own mobile included, so reconciliation's replayed step into the tile the player was drawn on was refused and slid sideways, every snapshot, until stamina was full; MORDHUO's step check now ignores mobiles (bodies are the sim's circles, as on the server). **Shard:** the bank window closes on the client when a step closes the bank (`BankBox.SendDeleteOnClose`); ground items decay after `mordhuo.groundDecayMinutes` (20); young player tickets delete themselves before UO:R | ⏳ Captain's test |
| 4.16 | **Turn caps; disarm lockout** (server `f2277d3af`, client `54ae221e9`, sim `18126c4`) *(Captain, 2026-10-13)*. Each attack has Mordhau's yaw **TurnCaps** (`TurnCapDegreesPerSecond`, 237.5-325 °/s from the weapon blueprints, e.g. longsword strike 253.75, stab 285; generated by `tools/mordhauprofiles.py`, profile version 4). While an attack winds up or charges, its aim turns toward the cursor no faster than that, and facing follows; a combo carries on from the last swing's aim; the release holds its aim as before, then facing snaps to the cursor. **Corrected 2026-10-14 (Captain):** the other way round: windup, charge and recovery aim freely, and the release keeps turning toward the cursor no faster than the cap (it used to freeze the character the moment a swing began). Actions tell the owner's client the aim mode (free, turn-capped, held), so it predicts and sends the same turned aim (`AimTurn` in the sim). `TurnCapScale` (1.0, 0 = off). **Disarm lockout:** after a disarm, no attack, parry, block, throw or dodge for `DisarmLockoutMs` (800), Mordhau's fumble on a disarm | ✅ Captain: katana and halberd right, lockout OK |
| 4.17 | **Riding** (sim `7a44e16`, server `892c73976`, client `62d11d1be`) *(Captain, 2026-10-13)*. A ridden mount has a **heading**: it turns toward where it's steered (at rest, toward the cursor) no faster than a full circle in `MountTurnStillMs` (2000) up to its walk, easing to `MountTurnGallopMs` (5000) at full gallop over the walk-to-gallop span, and moves along it: no strafing or backpedalling on a horse, and the horse faces its heading (the rider's swing aims where the cursor is; the weapon's own turn cap doesn't apply mounted). **Crash:** blocked by something solid at `MountCrashShare` (900 ‰ of the span) or faster, the mount stops dead for `MountCrashMs` (1500), can only turn at the standing rate, rears (the horse's group 5: `MountRearGroup`, `MountRearLastFrame` in combat.json) and whinnies (the mount's anger sound, 0xA8). **No overhead** from the saddle: it's a strike. **Gait under a swing:** the mount keeps galloping under the rider's pose instead of freezing its legs (its own frame counter). **The ridden sprite** (client `600f8dd12`, `ae57ba4e7`): a ridden horse is drawn from body 0x350, numbered like the rider (23 walk, 24 gallop, 25 stand, 26 the rider attacking, to 29), so the rider's pose group reached it (its attack stance: one front leg moving): its gait is the group it would have with no pose. 0x350 has no rear, so the rear action carries the creature's body (0xC8/0xCC/0xE2/0xE4, Action appendix) and is drawn from it, and the rider is moved with the saddle frame by frame (`MordhuoMountRear`: the horse's centre-of-mass shift from standing, measured with `tools/animdump`, written by `tools/mountrear.py`). The faction war horses (0x76-0x79, `body.def` aliases of 0xC8 and 0xCC rehued) take the offsets of the body they're drawn as (client `17ba91840`, 2026-10-23: the Captain's GM rode one and stayed in the air while it reared). A crash is judged on the speed into the wall since 4.28: at a slant a mount glances off | ✅ Gait under a swing, crash, rear and rider: Captain ("rear anim is great"). Turn rates ✅. No-overhead: the wheel's strike charged like a held click (fixed, server `49a19b7d6`) ⏳ |
| 4.18 | **Mounted side strikes** (server `fdf0de823`, client `a9a51fb63`, sim `be7f8c1`) *(Captain, 2026-10-13, after Mordhau's horse swings)*. From the saddle every attack is a strike (an overhead or stab becomes one; a wheel's strike is never held). The side is the one the cursor is on against the horse's heading at the press; the strike's aim is held square to the heading on that flank through windup and release, turning with the horse, and its 110° sweep runs **back to front** along the flank, against the horse's motion, so the blade's speed adds to the gallop's. The rider is drawn turned one facing toward that flank (the horse keeps its own; Action appendix i8), and the swing's frames play backwards to read back to front. `MountedSideStrikes`, `MountedSideTurnsRider`, `MountedSideReverseSwing` in combat.json. **The side is chosen by the client at the click** (server `6a194db7d`, client `e0d9c6018`): the cursor at that instant against the horse's heading as drawn (the horse chases the cursor, so horse-to-cursor is the player's centreline), sent with the press (AttackPress appendix, i8); the server's movement inputs lag the click by 30-130 ms and missed a flick-click-return. A rider's attack never touches the horse's steering (`05fedca5b`) | ✅ Captain: side bias, back-to-front animation, alternating left/right test all as intended |
| 4.19 | **Mordhau parry window, full morphs, trample** (server `6b59fa69d`, client `f71cde93c`) *(Captain, 2026-10-13)*. **Parry:** active from the press for `ParryWindowMs` 325 (Mordhau's base; a shield's `ParryWindowOffset` on top: kite +50, round +100); the pose is up exactly that long; a miss drops it at once while the 450 ms lockout runs in stance. The hold-while-a-blow-is-coming rule (4.15) is removed. **Morph:** the new attack winds up in full from the morph. **Trample:** a ridden mount faster than its walk running into a realtime player on foot drops to its walk; the one run down takes 5-10 by the mount's pace, is knocked away along the line between them (~0.5 tile), staggered 900 ms (turning only) and locked out of fighting 1300 ms (`Trample*`). Training dummies can be trampled too: damage, a knockdown, and a shove of one whole tile (they have no position between tiles); no one already down is trampled again. Only in war mode (Mordhau has no peace mode): going to war mounted, or mounting in war mode, the horse whinnies (its idle call, horse2.wav). Judged on the mount's velocity before the body collision bent it (sim `StepResult.IntendedVX/VY`, sim `8031384`, server `8d88cdb5d`): read after it, a gallop into someone looked like a crawl and tripped it only about half the time. **Riders** have no shaft dead zone (they swing down from above); since 2026-10-13 nobody has: point blank is a hit (`BladeDangerFraction` removed). **Parry sounds:** `ParrySound` (blade on stone), `ParryWoodSound` for `WoodenShields`. **Drag pickup** never swings. **Pickup reach** 2.0. Miss logs report the blade's closest pass | ✅ Trample tested (Captain, 2026-10-13); the rest ⏳ |
| 4.20 | **Couching, billhooks, frontal stops, unhorsing** (sim `651b7c1`, server `f748f1148`, client `73519008c`) *(Captain, 2026-10-13)*. **Couch (F)**: at `CouchMinSpeedShare` (70 %) of the mount's full gallop or faster, with a weapon whose Mordhau profile couches (`CouchWeapons`: spear, halberd, pole axe, bardiche, short spear, eveningstar, estoc, and the shepherd's crook by its UO class), the weapon is lowered over `CouchLowerMs` (500: Mordhau's 750 made 50 % faster for UO's short sight lines) and held out at the stab's extension; whoever comes within its reach inside `CouchConeDegrees` (30) ahead of the horse is struck once: the weapon's own hit made steady (the middle of its damage range, UO's Tactics/Anatomy/Str/quality scaling, halved against a player) × `CouchDamageMultiplier` 3.48 (4.64 cut by a quarter for UO's short sight lines; Captain, 2026-10-13) × `CouchSpeedCurve` (0.75 at 75 % of full gallop, 0.90 midway, 1.0 full), then armor as for any blow; a grandmaster's couched halberd at full gallop lands about 67 through full plate (97 bare); and a rider is unhorsed. `CouchWeapons` lists what couches. The squarer the meeting the harder: damage before armor falls linearly with the target's angle off the nose, to `CouchConeEdgeShare` (0.5) at the cone's edge. Mounting with a couching weapon says "Press F to couch your weapon into a lancing position." **The carrot** (`WarCarrot`, Mordhau's couchable carrot): a skinning knife's damage, the dagger's timings, couches with a quarter more reach than it looks (`CouchReachFactors`); the client draws its item art along the skinning knife's in-hand frames (`MordhuoCarrot`, table from `tools/carrothold.py`), pointed ahead when couched. Every vendor that trades sells it (3 gold; `MordhuoVendorStock`, appended to each vendor's buy list in `BaseVendor.LoadSBInfo`). **Jousting:** two couched riders each in the other's point: the one whose target sits nearer their own centre line lands (the cones stand in for Mordhau's aimed tips), and the other is unhorsed with both hands emptied, for a couch's usual damage. Any rider a couch strikes, jousting or not, is unhorsed with both hands emptied. **Knockdowns** (unhorsed, trampled, struck on foot by a couched point, a guard broken by a couch; dummies too, shoved a tile): the death fall, lying `KnockdownLieMs` (1 s), then up over `DismountRiseMs`. A **stun on the feet** (an exhausted fighter punched) is drawn huffing and puffing, rooted: the crouch's frames 1 and 2 swaying every 450 ms (`StunPose*`, `StunBreathMs`). The panel draws a couch's cone on the mount's heading, shaded by damage share and labelled with the centre / edge damage before armor against a player at the current speed. **The lance** (Age of Shadows, 0x26C0: the Captain's exception to Directive 2) is in the fencing-and-polearms chest, uses the spear's profile on foot, and couches by its own rule (`CouchOverrides`: ×5.81 on 0.85/0.95/1.0, about 59/70/75 through plate) with the two-handed pose (`CouchTwoHandedPose`: drawn with the spear's animation, as Body.def says; its own has no lowered lance mounted), hued `LanceHue` 1153 to tell it from a spear. Couch only (`MountedOnlyWeapons`): it never swings, mounted or not, and on foot its bearer walks. Held at the mounted attack's farthest frame (`CouchFrameOneHanded` 2 on group 26, `CouchFrameTwoHanded` 3 on 29); every ending rewinds from there to rest at twice the lowering speed. Lifted on a strike, the moment the mount falls below 70 % of full gallop, when the weapon leaves the hand, or F again; the mount turns `MountCouchTurnFactor` (4×) slower meanwhile. On foot, a parry or held shield facing the point takes it for `CouchParryStaminaCost` (35): the mount keeps its speed and hops; without the stamina the point lands, the guard breaks, a stun, both hands emptied. **Billhook**: a landed stab with a `BillhookWeapons` weapon (war fork, shepherd's crook) pulls a rider off toward the attacker. **Frontal stop**: a stab (since 2026-10-30, server `0d8435591`: "stab only, not strikes or overheads"; a strike counted before) with a weapon ≥ `FrontalStopMinLengthCm` (120) landing inside `FrontalStopConeDegrees` (60) ahead of a mount at its walk or faster stops it dead (the crash); the rider takes the blow +7.5 % to +15 % by the mount's pace. **Unhorsed**: the mount is left standing; the rider is pushed away, drawn dropping from the saddle on a gravity curve, falls (Die1 pushed back, Die2 pulled forward), lies and gets up (`Dismount*`) | ✅ Couching, lance, cone, jousting, unhorsing tested (Captain, 2026-10-13: "it's INCREDIBLE!"); billhooks and frontal stops ⏳ |
| 4.21 | **Knockdowns, punches that floor, the queued parry** (sim `6cf6769`, server `b80208856`, client `61f67f432`; `Mordhuo/Combat/MordhuoKnockdown.cs`) *(Captain, 2026-10-17: "the player falls down animation is SO funny I want to really utilize it")*. **Punches knock down:** a landed punch from a person (a player, or an NPC with a human body: a creature's bite or claw isn't a punch) puts the target down instead of flinching them, with a chance from the puncher's Wrestling, `PunchKnockdownChanceAt0` 20 % to `PunchKnockdownChanceAt100` 90 % in a straight line; it comes before the exhausted punch's stun (4.12b). **Every knockdown** (shove, punch, trample, couch, unhorsing) now follows the same rules: **down, nobody is hurt** (blows, couches, thrown items, arrows and spell missiles pass over the body, a harmful spell cast at the ground doesn't pick it, and `PlayerMobile`/`BaseCreature.Damage` refuse damage, which covers whatever else; a blow whose contact comes after the rise lands, since contact is judged at that moment); **lying, the body isn't solid** (the fall goes out with the new action flag `ActionDowned`; server and client leave it out of the body circles, so it can be stepped over; solid again from the rise); **a parry pressed while down** is held and raised the instant the knockdown ends (`QueueParryWhileDown`), for a blow timed to land as you stand; **after getting up**, `GetUpGraceMs` 2000 before a shove or punch can put you down again, so two people can't keep someone on the floor (blows land as usual). **Every knockdown is 3 s** from fall to standing: `KnockdownLieMs` 1800 + the 600 ms fall and rise (Captain, 2026-10-17: "make all same"; was 1000, 2.2 s; server `a88083fbf`, combat.json version 10). **NPCs** go down too: frozen, drawn by actions while down (`UsesActions`); an NPC or dummy, which moves by whole tiles, is pushed a tile only by a push of `KnockdownTileShoveMinCmPerSecond` 300 or more (trample, unhorsing), so a shove or punch floors it in place. Captain: "punch ko works great". For other content (GTUO): `IsDown`, `IsLying`, `KnockDown(victim, by)`, and the `KnockedDown` and `Shoved` events | Built ⏳ Captain's test |
| 4.22 | **Animals and monsters go down; grunts** (server `98b170183`, client `110d260f7`) *(Captain, 2026-10-17: "even dragons once they're below a certain amount of HP can be KO'd or lanced to a 3s down state just like players")*. Every knockdown (shove, punch, couch, trample) can floor anyone whose body lies down: people, animals, monsters, dummies (not sea creatures; riders are unhorsed instead). **Its chance comes from the hit points left:** certain at `KnockdownFullChanceHits` 100 or fewer, then (100 / hits) ^ `KnockdownHitsFalloffPower` 2. 100 is a player's whole pool (50 + Str/2), so players always go down. Chosen from a survey of ModernUO's creatures: animals' median 48, monsters' 156; orcs 65, ettins 90, gargoyles 96 always; ogres 108 86 %, trolls 114 77 %, a cyclops 216 21 %, a drake 250 16 %, a dragon 486 4 %, an ancient wyrm 684 2 %, any of them once worn down to 100. A punch's Wrestling chance is multiplied by it; a resisted shove says "*name* stands firm."; unhorsing ignores it. **Trample** now reaches NPCs, animals and monsters, not only players and dummies. **The fall:** sent as a person's death groups (21, 22); the client plays an animal's or monster's own die group for its body (`GetDeathAction`), its frames stretched over the same span (`MapMordhuoFall`). **The grunt** *(Captain: "not same as death sound, that's way too melodramatic")*: a person going down plays one of UO's original oomphs at random, `KnockdownSoundsMale` 0x154–0x159 (moomph01–13) or `KnockdownSoundsFemale` 0x14B–0x14F (foomph01–09), found by the file names stored in `sound.mul`; anything else its hurt sound | Built ⏳ Captain's test |
| 4.43 | **Waves: a living sea from the classic pixels** (client `72078fe55` to `0bff7f614`, 2026-11-02; WATER.md) *(Captain: "this is how it would have originally been done, had it been done back in the day")*. Ocean tiles (land 0xA8-0xAB) and full harbour water statics (0x1797-0x179C) leave the chunk mesh and are drawn the way UO draws hills: each tile a grid of quads whose corners rise and fall (`MordhuoWater`, `UltimaBatcher2D.DrawWarpedQuad`), the original 44x44 art stretched across them, lit by stretched land's normals through a new shader mode `WATER` (scaled so flat water keeps the art's brightness). The surface is an FFT wind sea after Tessendorf (`MordhuoOcean`: two cascades, 61 and 15.9 tiles, 64 x 64), evolving without repeating, with **foam** where the surface converges (the Jacobian), screen-blended toward sea-white. Calm over 4 tiles from land; docks never calm it (Captain). Wind locked at -70 (Captain). Every knob wanders on its own (the randomizer: smoothed random walks with gusts; switches flip and return). Fixes: crests drawn over pier planks and boats north of them (wave water drawn deeper than its tile, out at sea only), pier supports standing out of the water (statics below the water go as deep), the sea floor under harbour water (not drawn), black tiles at the window's edge (`CullMarginPx`), the seam piece 0x1796's comb of lines (`HiddenOverWater`). `mordhuo-water.json` beside the exe, re-read within 0.1 s; `-water` in chat; `tools/waterpanel.py` sliders with live values (a datagram to 127.0.0.1:8771). Defaults: the Captain's preset "nice" | ✅ Captain: "looks great"; player package 2026-11-02 |
| 4.42 | **New Boats: smooth orders, the shipwright, hulls** (server `093513f39`, `938b6e956`, `14816b469`; client `3ed895d70`, `ed4bb9b78`, `c171b5218`; 2026-11-01) *(Captain: BOATS.md items 1, 13, 16, 17)*. Spoken orders sail smoothly (`MordhuoBoats.Order`); a shipwright on Britain's pier (`DockShipwright`), every shipwright selling coal and torpedoes (new item, 100 gp); the bob in Z and an explicit sort tile for a gliding deck (`GameObject.MordhuoDepth`), so no part draws under the ocean. Hulls (B3): 390 hits; arrows, missiles and damaging spells on an empty deck strike the boat, not those aboard (`MordhuoThrow.HullOnPath`); crippled at 195, sunk at 0 with all aboard; "repair" for 1000 gold, a minute | Orders, shipwright, art ✅ Captain; hulls built, bot-tested, ⏳ Captain's test |
| 4.41 | **New Boats, B2: the bridge, steering like a horse, gliding, bobbing, coal** (sim `d763848`, server `1d43c5b0a`, client `fa2877a1a`; 2026-11-01) *(Captain: BOATS.md items 0, 2, 3, 14, 20)*. "I have the bridge" by the tillerman makes the speaker captain: their movement input steers the boat (`BoatController`, sim `BoatSim`: horse-style heading, 2 tiles/s with run, half without) while their body stands still (`Protocol.Bridge`); "Release bridge" gives it up. The boat keeps an exact position and the multi steps a tile at a time beneath it (`BaseBoat.Teleport`, carrying everyone aboard, 4.40), turning a quarter as the heading passes the boundary. Clients draw the boat, its parts and those aboard at the exact point (`Protocol.BoatState`, client `MordhuoBoats`), so it glides, and every boat bobs. Coal (new item) burns a tile at a time from the hold, the cook sells it. Values in `boats.json`, on the `[Gtuo` panel's Boats page. Bot-tested: steering, turns, coal, the captain held and carried | ✅ Captain, 2026-11-01: "tested good". Local only |
| 4.40 | **New Boats, B1: riding a boat without snapping** (sim `c1ed989`, server `75b7a6b38`, client `1ccbc421f`, GTUO `e8b6214`; 2026-11-01) *(Captain: BOATS.md, the whole plan and its rulings)*. A boat moves the people aboard by whole tiles or turns them a quarter about its centre, which MORDHUO took as a teleport: a rider's state reset to the tile's centre and the client's prediction thrown away at every step. `BaseBoat` now calls `MordhuoMovement.Carry` first; the state goes with the deck (`DeckCarry`), keeping the place within the tile and the momentum, and the client carries its prediction alike (`Protocol.Carried`, 0x89, within protocol 6). The six boat deeds are in the bandages-and-potions arena chest; `[NewBoats on\|off` (`boats.json`), also on the `[Gtuo` panel's Boats page. Bot-tested: a ride of 6 tiles slow with a walk on deck, a turn about, 15 tiles fast, never resynced (`MovementController.Resyncs`) | ✅ Captain, 2026-11-01: "smooth player movement while on boat in motion/turning is working well". Local only |
| 4.39 | **The casting pose ends with the cast; Q breaks off a cast in peace mode** (server `a2309d9d4`, client `03010e14a`; 2026-10-28) *(Captain: "a weird delay after casting/holding a spell of ~3 seconds during which the char animation is slowed and the animation is frozen"; then "q to cancel cast doesn't seem to work at all")*. **The stall:** the casting pose went out once, over the cast time, and nothing ended it; the client holds an action's last frame, still slowing, until an end arrives, so every cast ran into its 3 s hold limit (`MORDHUO_ACTION_HOLD_LIMIT_MS`). The server's own slow had already stopped on time (`ShapeInput` reads `IsCasting`). `MordhuoMagic.OnCastEnd` now sends the end the moment casting stops: the cast finishing, as the cursor comes up (`CastTimer`), or disturbed (`Spell.Disturb`); a combat state under way sends its own instead. A Q break-off lowers the hands, then ends the pose, unless a new cast or attack has taken over. **Q:** the client sent it only in war mode (`MordhuoCombatInput`), and spells are cast in peace mode too, so a break-off never reached the server; Q now goes whenever MORDHUO movement is on and no cursor or held item is up (the server ignores it with nothing casting or winding up) | ✅ Captain: the stall fixed; Q built, ⏳ Captain's test |
| 4.38 | **A death's fall no longer freezes half-way for onlookers** (client `76c85b198`; 2026-10-27) *(Captain and a player, on the droplet: the dead player's body "mid-falling down" left standing beside the ghost, untargetable, the same on both screens)*. On a death the client keeps the old mobile under a stand-in serial (top bit set) to play the fall, and removes it only when the fall runs out of frames. It kept MORDHUO's motion state, which nothing updates again; killed mid-skid (moving with no input held, as any knockback is), the skid's frame hold (`NoIterateAnimIndex`) stopped the fall where it was, for good; a held crouch or action pose did the same. The victim's own client never makes a stand-in, which is why only onlookers saw it. `Mobile.ClearMordhuoForDeath` now clears it all as the fall starts. **Death lag, measured locally** (`build-check/deathlag/`: a stage bot kills three townsfolk, then dies three times, net stats on, the profiling build): no hitch on the server at any death, the longest gap between ticks 26 ms; loop work up to 50 ms a second for a second or two after a townsperson's death, 34 on a player's. **The cause, found** (client `9c5de8ed5`): ClassicUO's death screen (`EnableDeathScreen`, on by default) stops drawing the world for 1.5 s on one's own death, "You are dead." over the last picture, which read as a ~2 s freeze. The client's death watch (`MordhuoDeathWatch`: every frame's gap, update, draw and slowest packet; `localclient/mordhuo-death.txt`) saw no frame over 50 ms at two deaths and two resurrections; the Desolation season swap, first suspected, was no part of it (`-deadworld normal` changed nothing). MORDHUO switches the death screen off at Welcome, as it switches Enter-to-chat on | Built; ⏳ Captain's test |
| 4.37 | **Jump replaces the dodge; mounts let go 15 s after dismounting** (sim `4011025`, server `d3a59781d`, client `45038c79e`; 2026-10-27) *(Captain: "disable dodge and replace with jump: space jumps, elevates char (on foot or mounted) on the z-index which permits passing through any blocking NPC/monster, does not affect swing/arrow/magery hits. draw shadow under char/mount and jump height should be 50% of char height & mount height"; "mount ownership: remains for only 15 seconds after dismount, after that, mounts can be mounted by anyone - and they don't wander when un-owned no matter how long, but wild horses should still wander normally")*. **Jump:** Space takes off, war or peace mode, on foot or mounted, from idle or a recovery (not mid-attack, parry, block, throw, feint or flinch, nor stunned, down, frozen or in a lockout), for `JumpStaminaCost` 12 (checked against Mordhau by the Captain, 2026-10-27; the blueprint's `JumpStaminaCost` reads 10; the rider's when mounted). `JumpMs` 500 in the air on foot, `MountJumpMs` 560 mounted, `JumpCooldownMs` 150 (movement.json, appended to Welcome's values at 28-31; the dodge's places 13-16 go as 0, so an older client dodges no more). In the air the body keeps the momentum it took off with, unsteered and unbraked (a running jump carries about 2.5 tiles), and meets no other body nor is met: it passes over anyone in the way, tile-moved NPCs and monsters too (`PlayerMobile.CheckShove` lets an airborne player onto any mobile's tile); walls still stop it. Blows, arrows and spells reach it as on the ground (no hit check reads the jump). Observers get `Protocol.Jump` (0x88: serial, take-off tick, air ticks) and draw it on their render tick. **Drawn** raised on a parabola to half the height of its sprite, or of its mount's, measured from the side (`tools/animdump height`: a person 57 px, a horse 72, a llama 67, ostards 74-84), so mounts jump higher; the air times follow one gravity (sqrt(72/57) = 1.12). A soft shadow stays on the ground: the footprint straight below, round under a person (0.3 tile), long along a mount's facing (0.8 by 0.3), 0.8 dark at the centre to 0.5 at the edge (0.45 / 0.1 at first read about a third: Captain); ClassicUO's own skewed shadow is left off while in the air. **A mount standing still rears instead** (Captain, 2026-10-27; sim `41723b9`): the crash's rear, stopped and turning only, no jump stamina. Panel: `jump`. Stage bots: `jump` (`dodge` reads as a jump). **Mounts** (`Mordhuo/MordhuoMounts.cs`): a player owns a mount while riding it and `OwnershipAfterDismount` 15 s after getting off by any way (dismount, death, unhorsing); then it is let go: no longer the owner's follower, it stands where it was left (`CantWalk`, which also marks a let-go mount through restarts) and anyone may get on, the first to do so owning it (the server takes clicks one at a time, so a second rider finds it gone). A new owner by any path, taming included, lets it walk again; one let go and never ridden goes in three days (ModernUO's abandoned pets). Mounts left owned and unridden at a world load are let go 15 s after it; stabled ones keep their owner. Wild horses are untouched. *Found on the way:* a dismounted horse kept its rider as master, so every horse left behind by a death or an unhorsing took a follower slot for good; one was enough to refuse Summon Daemon (5 of 5 slots) | Built, sim-checked (30 and 60 Hz), compiled; ⏳ Captain's test |
| 4.36 | **The arena's stable master; the dummies in the street, planted** (server `b9deffbf7`, 2026-10-24) *(Captain: "add a standard horse vendor standing behind the line of genarena chests"; "remove all extra dummies, leave only the default ones and reposition them into the middle of the street please. then make them unmovable, but can still be knocked down as current")*. `ArenaStableMaster` (`Mordhuo/ArenaStableMaster.cs`), a stock animal trainer that stands still, is kept by the arena's rebuild one tile behind the middle of the chest row, on the side away from the arena's dummies (beside the Britain inn: (1479, 1618)); it moves with the chests and goes with them. The four dummies run south down the middle of the street, at x 1485 from y 1603, 3 tiles apart (still, swinging, parry, GM parry); the test dummies elsewhere were removed (only MORDHUO's: the classic decoration dummies stay). A knockdown no longer shoves a dummy a tile (`ShoveOneTile`): it falls where it stands. `[GenArena`'s dummy layout is also reachable headless: `Configuration/Mordhuo/arena-dummies` ("1485 1603 south") at startup lays them, saves, and is removed | ✅ Deployed 2026-10-25 01:26 UTC (droplet and local) |
| 4.35 | **E puts on what's in your pack** (sim `e5bf2a8`, server `c9a519df6`, client `cfeac4c5b`; 2026-10-24) *(Captain: "E key on items in pack should equip them if able, swapping for current if something in slot already")*. E over an item in one's own pack (any bag in it) that can be worn sends `Protocol.Equip` (0x0A, its serial); the server (`Mordhuo/MordhuoEquip.cs`) puts it on, and what held its layer goes into the pack where the new piece lay, as does what holds the hands it needs: a two-handed weapon clears a one-handed weapon and a shield, a one-handed weapon or a shield a two-handed weapon. If it can't be worn (strength, a conflicting layer), all goes back. Paced like a lift (`Mobile.ActionDelay`). E elsewhere still picks up. Bot-tested (`build-check/z-arrows/equip.py`): a broadsword worn, then the bow (the broadsword to the pack), the heater shield (the bow off), the katana (beside the shield) | ✅ The Captain, 2026-10-25: "E and horse range test ok". Server on the droplet since 2026-10-25 01:26 UTC and local; local, admin and player clients rebuilt; the website uploaded by the Captain 2026-10-25 |
| 4.34 | **A rider reaches a quarter further** (server `5fc479178`; 2026-10-24) *(Captain: "mounted swings need to account for the idea that the rider can hold their saddle and lean in any direction for extra reach ... the horse is reducing the usable space around the horse"; "despite horses having an advantage, they have specific weaknesses: frontal spearing and hooking mainly, so giving them a range boost kind of balances that a bit")*. A mounted swing's reach, arm and weapon, is `MountedReachFactor` (1.25) of the same swing on foot, in the hit check, the wall check and the release estimate alike; the weapon trail, sent with the hit check's reach, grows with it from the same point. The couched lance keeps its own reach. Bot-tested (`build-check/z-arrows/ingame.py mounted`, broadsword, a dummy 1.597 tiles off): on foot 3 misses (reach 1.545), mounted 3 hits | ✅ The Captain, 2026-10-25: "E and horse range test ok". Server only: droplet since 2026-10-25 01:26 UTC, and local |
| 4.33 | **Ground aims through the camera; nothing lost at the view's edge** (client `6e815f1b4`, `d66949aeb`; 2026-10-24) *(the Captain, playing: "2 tiles short and it hits, but 1 tile short and it goes over", a roof corner's arrow "about 2 tiles up/right", and a fall with nobody near)*. **Aim:** the cursor's offset was read as world pixels from the player, but it is screen pixels from the viewport's centre: the camera scales the world by its zoom (the Captain's `default_scale` 0.5-0.6 draws it 1.7-2x) and shifts it by the peek toward the mouse, so every ground aim came out too far and a roof aim's lift landed off along the line of sight. Now `(screen + Camera.Offset) × Camera.Zoom`; aims at a body were already right (the body's drawn tile). It predates 4.29; the chest-height rule (4.32) made it plain. **Invisible mobiles** (a player's report, 4.28's unseen log): the client predicts the player ahead of the server, so at the view's edge it counted 19 tiles where the server counted 18, let the mobile go, and the server, still counting it in range, sent only movement, which the client ignores for what it doesn't know. Three muggers robbed the Captain unseen within six minutes; the log's line at the third: "a movement update 3 tiles from the player; let go 10.7 s ago: past the client's view range (18), 19 tiles off then" (over a hundred such a minute in a crowd). Under MORDHUO movement the client's own cull now waits 4 tiles more (`MORDHUO_CULL_MARGIN`, mobiles and items on the ground); what leaves the server's range it removes as before | ✅ Aim: the Captain, 2026-10-24: "archery tests well". ⏳ The edge of view awaiting a sighting. Client only: `dist` `ebb807b` (pushed), player package rebuilt (upload the Captain's); the droplet needs no update |
| 4.32 | **A player's arrow passes chest height over the tile aimed at, and lands 4 beyond** (sim `2214d02`, server `2f09436d9`; first built 2026-10-24 as a ±1-tile snap, `be4241515`, then replaced) *(the Captain, 2026-10-24, after playing: "when I click a tile the arrow should pass through at chest height of anything standing in that tile, and hits (even if it's a cat which isn't very tall, we ignore actual monster/animal/NPC heights.) if the tile is empty, the arrow falls ~4 tiles past the tile I selected. thus a shot 4 tiles short would just barely reach the target. the further past I fire, the higher the arc, and the increased chance to fly over"; speed and lead stay)*. A player's bow or crossbow shot, at a tile or at a body (the same rule, so a click on someone and on their tile behave alike), keeps the bow's speed and is bent by **its own gravity per shot** (`Ballistics.ArcThrough`) through `ShotAimHeightCm` 110 over the tile, at that tile's height, and down to that height `ShotLandPastTiles` 4.0 further on; close in, where that would curve it upward, it flies straight (no gravity: about 2 tiles and nearer). Gravity works out at 0.73 g at 4 and 10 tiles, 0.53 g at 17; apex 165 cm (it only falls) at 4, 181 cm at 10, 223 cm at 17. Aimed past someone, the arc is higher where they stand, until it clears them. **Every body meets an arrow from its feet to `ShotBodyHeightCm` 180**, whatever the creature. A roof tile is aimed at chest height above it like any other (`ShotRaisedAimCm` is gone), and the world check stops the arc where it meets a parapet. Sideways aim, lead, spread and NPC shots (true gravity, 4.30) are unchanged; 4.32's snap (`BodyNearAim`, `ShotRangeToleranceTiles`) is removed. A body is now met where the arrow **enters** its reach, not at its closest approach (`Ballistics.MeetsBody`): one coming down into someone just before landing hit the ground instead. **Why the first build failed in game** (06:50, every ground aim at the dummy landing with no hit at 10 tiles): the stage cues aimed at `[1440, 1697]`, a tile's corner, while bodies stand at tile centres, so every shot ran 0.5 tiles to the side of the dummy, just outside the body's reach (0.475), and the snap rejected it for the same reason; the +3 aim hit only because its slant brought the line within 0.4. The cues now aim at tile centres. **In game** (`build-check/z-arrows/ingame.py range`, Bruno with a bow on the bank street at (1430, 1697), a training dummy 4, 10 and 17 tiles east, 3 shots each; aims relative to the dummy): at 4 tiles every aim from 2 short to 6 past hit (4 short is behind the shooter); at 10 tiles, 4, 2 and 1 short, on it, and 2, 3 and 4 past hit, 5 and 6 past flew over; at 17 tiles every aim from 4 short to 6 past hit (aims past 18 tiles are held at `ShotMaxRangeTiles`, a tile past). Offline the arc clears the target from 4.5 tiles past at 10 tiles, 6.25 at 4 (bow; 6.0 heavy crossbow), and aims up to 4.5 short still reach it. A cat on the tile was hit every time it stood there (6 of 6; the misses were shots after it had wandered to the next tile). Roof (`ingame.py player`, dummies on the bank roof): the edge hit from 2.5 tiles out (was 3.5 under 4.29's solve), one back from 2.5, two and three back from 3.5; closer, every arrow strikes the wall and falls. **ArcherAI:** an archer with a realtime target above it but no sight of it steps back as for a blocked arc, and a step toward a target below is now a straight step: on the roof the old path-finding step led away from the edge and left it unable to shoot. NPC runs: an archer 4.5 tiles out hit Bruno on the roof edge 11 times in 45 s; a rooftop archer hit him from 2.5 tiles out (11 hits). Still open (TODO 55): an archer that never saw its target (at the wall's foot, the target behind the parapet) never takes it up, since UO's target search needs line of sight; and the `player` take left its four dummies on the roof, which drew the rooftop archer off until they were cleared | ⏳ Built, bot-tested in game; awaiting the Captain's test |

| 4.31 | **Shadows straight down; projectiles drawn at their height** (client `c631f86d6`) *(the Captain, 2026-10-24, after trying 4.29: "the projectile's shadow is critical to get right to judge altitude in flight, once it transitions to above roof tiles I can't really tell what's going on with it. they feel too high but without the shadow i can't tell. can we assume a direct overhead sun and simply project a shadow directly down to whatever tile is below the arrow")*. The shadow lay on the shooter's level, and the projectile and shadow were both placed in the world at that Z, so over a roof the roof was drawn over them (effects sort by their own Z). Now the shadow lies right below the projectile on the highest surface the client has there at or under it (the land, its slope from the tile's corners, or a static, multi part or item that is a surface, a roof or impassable): on the street, then the parapet's top, then the roof, and back down to the street past the far edge. Same black shadow, no offset or scaling. Arrows, bolts, missiles and thrown items alike; one tile lookup per projectile per frame. Each is placed at its own world height, so both sort with what they're over. **"They feel too high"** (offline, `shotsim-results.txt`, bow): a shot from the street at someone on the bank roof's edge climbs from 165 cm to about 340 cm above the street (3.5–7.5 tiles out), crosses the parapet 32–57 cm above its top and reaches the target 114 cm above the roof, chest height, still rising: not high for the target, but it read as 3.4 m over a shadow on the street hidden under the roof. Where arrows do lob is long flat shots: 166 cm at the top over 6 tiles, 194 cm over 10, 329 cm over the 18-tile range, because the bow is slow (15 tiles/s, about 18 m/s; a real bow looses at 50–60). A faster `SpeedTilesPerSecond` would flatten them (not changed). UO's art draws a height 1.4 times taller than the same ground distance (a person, 180 cm, is 64 px; a tile of ground across the screen 31 px), which exaggerates any arc | ⏳ Built; awaiting the Captain's look |

| 4.30 | **NPC archers shoot aimed arrows** (sim `576d511`, server `ee515eab5`) *(the Captain, 2026-10-23: "NPC archers will definitely need this too so that players can't just snipe from a rooftop forever")*. Until now an NPC's bow at a realtime player shot classically: UO's hit roll and a homing arrow, whatever stood in the way. Now, as 4.3d did for melee, the shot (`BaseRanged.OnSwing`, after UO's own one-second stand-still and harmful checks) is a MORDHUO arrow: **drawn** over the bow's draw time (`Ranged`, 900 ms for a bow), the NPC's classic shooting animation the tell, then **loosed** at the player's centre mass at their real height (4.29). The NPC aims only from what a player could see (Phase 4b, "same information"): where the player stands and how high, and how they move, **led** by `NpcLeadShare` 0.8 of that motion (it can't know where they'll turn), with a **spread** (one standard deviation, across and up and down) of `NpcAimSpreadDegrees` 6 at Archery 0 narrowing to `NpcAimSpreadDegreesGm` 1.5 at 100: no perfect shots. The arrow flies, can be dodged, meets walls, parapets and roof edges at its height and falls off them like a player's. Damage stays the bow's UO hit (`ShotHit`, with the flinch); the rate is the NPC's weapon delay, or the draw, release and recovery if longer; NPC ammunition isn't spent (as in UO; ArcherAI still flees with none in its pack). **Reachability:** before drawing, and again at the release, the error-free shot is followed through the world (`Ballistics.Reaches`); if it would not reach the player, nothing is loosed (a draw is let down) and the NPC looks again after `NpcBlockedRetryMs` 500, so it never fires on into a parapet (its spread can still clip one now and then). **Another spot:** ArcherAI, finding its arc blocked, steps back from a target above it (which flattens the angle over the edge), while within the bow's `MaxRange`, or toward a target below it; with UO's stand-still second before each shot it works back a tile at a time until the arc clears. Cheap, since the AI's own `WalkMobileRange` does the moving; other AIs (a melee AI holding a bow, ArcherGuard's own) don't reposition. NPC against NPC stays classic. **Offline** (`build-check/z-arrows/shotsim`, `shotsim-results.txt`; two sim checks), Britain west bank, bow: an archer on the street has a clear arc to someone at the roof's edge from 3.5 tiles out (one back from 4.5); started at the wall's foot it steps back to 3.5 (a target a tile or two back: 4.5). Hit rates on someone standing at the edge, by Archery 0 / 85 / 100: from 3.5 out 31 / 75 / 84 % (the spread clips the parapet), from 4.5 out 29 / 89 / 98 %, from 7.5 out 16 / 71 / 92 %. Walking along the edge (2.5 tiles/s), Archery 85: 58–81 % with the 0.8 lead, 0–3 % with none. An archer at the roof's edge firing down has no arc to someone within 1.5 tiles of the wall's foot (the parapet) and can't step closer: hugging the wall under a rooftop archer is safe; from 2.5 out, 69 % at Archery 0 and 100 % at 85. On open ground at 10 tiles (the bow's `MaxRange`), standing / walking / running across: Archery 0 18 / 18 / 16 %, 50 41 / 37 / 28 %, 85 74 / 63 / 35 %, 100 92 / 74 / 30 %. **In the world:** the curated pre-T2A spawns hold no hostile archer (only the hireling ranger and bard archers, and bowyers), so this bites where staff place archers (`[add RatmanArcher`) or GTUO arms townsfolk with bows (a proposal, TODO 55) | ⏳ Built, offline-checked; **bot-tested in game 2026-10-24** (`ingame.py npc-up`, `npc-down`): a RatmanArcher starting 4.5 tiles out walked in to 2.5, found its arc blocked, stepped back to 5.5 and hit Bruno on the roof edge 8 times in 33 s; on the roof, it never hit Bruno at 0.5–2.5 tiles from the wall and hit from 3.5. Started at the wall's foot it never took Bruno as a target at all (classic line of sight over the parapet fails, so the step-back never runs) and wandered off along the wall; awaiting the Captain's test |

| 4.29 | **Shots aimed in 3D; arrows fall off walls** (sim `ede00e5`, server `e2720b220`, client `040eb4567`; `Mordhuo.Sim/Ballistics.cs`) *(2026-10-23: a player's report, "archery (and possibly magery) don't target right when aiming at a target on a different z-axis, the roofs being commonly used in UO"; the Captain: account for the target's z in the trajectory, height off the ground and angle, "too sharp and it hits the wall and falls, and spells simply dissipate on impact with the wall", arrows should fall, not vanish, perhaps more range; the natural behaviour first, his tile example after)*. **Before:** the client found the aim's ground point as if everything stood on the player's own level, so a roof 20 Z up (80 px higher on screen) was aimed 1.8 tiles beyond or short of itself along both axes; the server solved every shot to cross chest height (or land) at the shooter's own level, judged walls at that height (±2 Z, at most 40 above the shooter), bodies at any height (an arrow under a roof could strike someone standing on it) and the ground as the shooter's plane (shots off a roof landed in mid-air); a shot that struck a wall ended there (35 % left an arrow below, else it vanished), a missile too; clients drew every projectile at the viewer's own Z. **Now:** the client aims on the surface under the cursor at its height (land, a floor or roof top, an item; a wall or tree at its foot) and sends that Z with the input (a body's: its feet). An arrow or bolt is solved (`Ballistics.Slope`, the low arc) toward centre mass, `ShotAimHeightCm` 110 above the feet of the body aimed at, at whatever height; ground aimed at catches the shot there, unless it lies `ShotRaisedAimCm` (100) or more above the shooter's feet (a roof), when the shot goes for the centre mass of whoever would stand there (the Captain: "firing arrow targeting tile on a roof angles the arrow up to aim for the center mass of an NPC standing in that tile"). Missile spells fly straight from chest height to chest height above the click (level on flat ground, as before). In flight, throws, shots and missiles meet the world at their real height: each tick's move is judged tile by tile (its own, the next, a corner it cuts) against the land and whatever is impassable, a surface, a roof, a window or no-shoot (UO's line-of-sight flags; a floor or roof slab taken as 1 Z under its top): a solid whose top it is below stops it, a surface it comes down on catches it (roofs and hillsides too), a body is struck only between its feet and the top of its head (`BodyHeightCm` 180). A shooter flush against a wall shoots from the body's centre (the arrow used to appear 0.4 tiles out, inside the wall) and meets the wall. **A shot or thrown item that strikes a wall, tree or roof edge falls** from there, knocked back at `ShotReboundShare` 0.05 of its speed, with `WorldHitSound` or `TreeHitSound`, and lies where it lands (an arrow `ShotRecoverChance` 35 % of the time, as before); a missile **dissipates** there, fading over 0.5 s (`EndDissipated`). Clients get each flight's ground Z and where the world will stop it, follow it there and hold it (no overshoot into a roof or wall while the end is on its way); an arrow off a wall is the same id sent again. **Range:** `ShotMaxRangeTiles` 12 → 18, UO's view range (12 fell short of what a player sees, and a shot onto a roof wants room to stand back; profile version 12 moves a file still holding 12). Drops and disarms keep their flat ground; old clients aim as before. **Natural behaviour, offline** (`build-check/z-arrows/shotsim`: the same Ballistics code on the map's own bank from `export_solids.py`; results in `shotsim-results.txt`; six sim checks): the west bank's south face (x 1423–1441) is a wall z0–20 with a **parapet z20–25** on its edge row, y 1692, and the roof at z20 behind it, so whoever stands "at the edge" is at y 1691, a tile in from the wall's face, behind 56 cm of parapet; the street in front is z0 for 8 tiles (y 1693–1700), then a hill. Bow (15 tiles/s), shooter at x 1430: flush, and up to 2.5 tiles out, the arrow strikes the wall or parapet (z 15–24) and falls at its foot; from 3.5 tiles out it hits someone at the edge (21° up) but not a tile back (it meets the parapet's top, z 25, at 25.0); from 4.5 it hits them 0–3 tiles back. Crossbows (flatter): the edge from 3.5, a tile back from 4.5, two or three back from 5.5. Magic Arrow (straight): the edge from 5.5, a tile back from 7.5, two back from 8.5 (where the street starts up the hill, z 2 and 4), three back not within its 12 tiles. With the parapet taken off (a plain roof edge): bow, the edge and a tile back from 1.5, two or three back from 2.5; Magic Arrow, the edge from 2.5, one back 3.5, two back 4.5, three back 5.5. **Against the Captain's example** (flush: no; a step back: yes; he steps back: no; step back again: yes): on a plain roof edge it holds exactly for a missile, a tile out for every tile he stands back (chest height to chest height over a 224 cm roof: the line clears the edge when the shooter is as far out as the target is in), and roughly for arrows, which come down onto the roof on their arc and need less (about half a tile per tile back at the bow's speed); the bank, with its parapet, needs about three tiles more before the first hit, and past that the arc makes the target's depth matter little. Shooting down from the roof, the parapet catches shots at someone one or two tiles out from the wall; from three out they hit | ⏳ Built, offline-checked; **bot-tested in game 2026-10-24** (`build-check/z-arrows/ingame.py player`: Bruno, a bow, dummies on the west bank's roof; every shot from 0.5–2.5 tiles out struck the wall and fell; the edge hit from 3.5, 1–3 tiles back from 4.5, as predicted offline); awaiting the Captain's test |

| 4.28 | **First player reports: horses glance off walls, doors, spells on NPCs, health bars, the unseen log** (sim `03560a9`, server `9652c5d66`, client `57bbba097`, GTUO `36afdac`; `dist` `1de44ab`) *(2026-10-23: a player's first feedback; the glancing, doors, spells on NPCs and health bars are a player's reports and ideas, the unseen log the Captain's; the Captain: "horse angle is a good idea", "NPCs should be vuln to all spells including paralysis")*. **Glancing off walls:** a ridden mount crashes (4.17) only at all but full gallop and only into a wall met less than `MountCrashAngleDegrees` (10) off perpendicular; at more of a slant it glances and slides on along the wall, keeping the share of its speed that runs along it. *(Revised the same day, sim `ab7e014`, after the Captain's first try: "nudged against a wall at nearly the same angle as the wall and it still stopped and reared ... disable the collision rear entirely unless the horse is at absolute max gallop speed ... reduce the 18 degree min to 10 or so". His try had run the old rule: the local shard had been restarted on the build from before 4.28, nothing having rebuilt it, and the new client falls back to the old rule against such a server.)* The speed gate is `MountCrashShare`, now 980 ‰ of the walk-to-gallop span (9.9 of 10 tiles/s; was 900, 9.5; the live movement.json files hold the old value and need editing), on the whole speed; the angle comes from what the wall took off the velocity against the velocity it met. `MountCrashOnImpact` 0 is the old rule (any contact at speed); a server from before the angle (`dist` `1de44ab`, judging the speed into the wall against the gate, about 18° at full gallop) reads as 18. Sim checks: head-on crashes, 5° crashes, 15° and 60° glance, head-on short of full gallop doesn't. **In game** (stage bot `stbruno` on a horse, galloping 20 tiles at the fence at x 1663, y 1631–1647, east of Britain; takes in `build-check/crashtest/`; angles measured from its path, since a placed horse curves for its first second): 0° and about 6° reared; about 9.5°, 14°, 17°, 22° and 33° glanced; 45° slid along the fence at about 5 tiles/s and 75° (a nudge along it) at about 9.4, then rode on past its end. **Doors:** auto-open looked only at the tile faced, and moving into a wall at an angle slides along it, facing along it, so a door beside the player was only opened walking straight at it (a player: "requires you to walk exactly perpendicular"). The client's auto-open and the server's door macro now also look where the player steers: a diagonal heading takes in the two tiles it is made of (a straight heading only its own, so walking past a door doesn't open it), and a new heading pressed against a door tries it; beside the facing, only a shut door is opened. **Spells on NPCs:** UO keeps area spells and fields off innocents unless the caster is red (`SpellHelper.ValidIndirectTarget`), so fields did nothing to the blue townsfolk; any uncontrolled, unsummoned NPC is now in reach (a crime, as a blow is), innocent players and others' pets and summons not. Player summons (blade spirits, energy vortexes) go for townsfolk too, as in classic UO. And GTUO moved its townsfolk without asking whether they were paralyzed: now held (GTUO.md 11h). **Health bars:** with a target cursor up, a press on a mobile that moved 5 px pulled its health bar off and the click went to the bar, not the target (and with ClassicUO's "Sallos easy grab", any swing dragged over someone did); in war mode or with a target cursor up, no bars are pulled (peace mode still pulls them). **The unseen log** *(the Captain: NPCs killing him unseen, their weapon trails showing)*: a trail is drawn at the server's place only when the client has no such mobile, so the client hadn't got it while the server thought it had. Not a cap: the server's batches hold 3,600 a player, the client none. Not found yet: the server sends a mobile that walks into range (18 tiles; `SetLocation`), the suppressed classic steps (4.25) aren't how it learns of one, and the client lets mobiles go only past 24. The client now logs, to `Logs/mordhuo-unseen.txt` beside the exe, any trail or movement update for a mobile it hasn't got within 16 tiles (trails go to clients within 24, mobiles within 18: further ones are expected), with how far, and when and why it last let that one go (the server's remove, its own view range) or that it never had it; once a serial per 10 s, at most 2 MB. Next, from what it shows: a request for the missing mobile. **Not fixed:** NPCs "glitching around and teleporting at mach speed" (a player; not seen by the Captain): no cause found. An NPC's body snaps to its tile beyond 2.5 tiles and glides at a capped walk below that. NPCs "walking through walls": most likely GTUO's walkers passing shut doors without opening them, kept so (Captain: "better to not clog doors"; GTUO.md 11h) | Built; on the droplet 2026-10-23, the revised glance at 20:42 UTC (Captain: "all good now") |
| 4.27 | **Overheads that fall; knockdowns stepped over; the trailer's fixes** (sim `f4ef2b5`, server `72fcb88eb`..`1b8cb6d5f`, client `2d73d3245`..`7bc2dd195`; `dist` `e163d42`) *(2026-10-20, found and fixed while shooting the trailer, `stagecraft/`)*. **The hand:** a release keeps the mirror (and with it the hand) it began with, and a strike sweeps by the mirror as drawn, Up and Down inheriting the facing before them (the art's own rule). **The overhead falls** (Captain: "arcing downward"): over the release the blade comes down from `OverheadTopDegrees` 110 above level to `OverheadBottomDegrees` 30 below, reaching along the ground as cos(elevation) of full reach, so a near target is hit before a far one; its trail sweeps out as it falls. **Dummies:** training and parry dummies' gear is bolted on (worn or mugged pieces come back, hits restored), and the swinging dummy swings only at a connected player and harms only players (it had killed townsfolk after the cast logged out). **Lying down** a body meets no other bodies, so whoever steps over it no longer pushes it along (Captain: "downed players should not be pushable"), and **no one turns while knocked down**, from the fall until standing (Captain), the client holding it through the rise. **Overlap:** a body starting a tick inside another eases out at up to half a walk instead of springing out at a run, and two on one point part by serial order (Captain: "a nudge should occur so they're not stuck together"). **Trample** (Captain: "aye, fix it"): it looked only at where the mount ended its tick, and at a gallop stopped one tick short of anyone standing still, so they were never trampled; it now looks along the mount's intended motion. **Client:** a server teleport of more than 4 tiles is taken at once from its `0x20` (standing objects at the new place were culled after recalls and gates). **Telemetry:** a thrown weapon's hit named `thrown` twice (strict JSON readers dropped the line). **The filming camera** (`MORDHUO_CAMERA`, off unless set): no own body, gumps, weather or night; the view follows `camera.json` | ✅ Overhead (Captain, 2026-10-20: "great, much better"); the rest tested with the stage bots, ⏳ Captain's test |
| 4.26 | **Ghosts pass through everyone** (client `b1e5cd601`, 2026-10-19). The server gave a dead player no bodies to meet, but the client still predicted every living mobile as solid, so a ghost was held up at every townsperson and player; it now predicts none, as the server | Built |
| 4.25 | **Smooth NPCs** (server `7133d82d7`) *(Captain, 2026-10-19: "give NPCs the new MordhUO 360 degree smooth movement, but their combat remains classical")*. `[SmoothNpcs on|off` (Administrator; `Configuration/Mordhuo/smooth-npcs`). Every non-player within 24 tiles of a MORDHUO player gets an `NpcGlide`: the NPC still moves tile by tile as UO moves it (AI, GTUO's walkers, pushes), and a body glides after its tile with momentum (pace from its steps, aiming 0.4 of a step ahead, pull 6/s, MORDHUO's acceleration), so the stair-stepped path is drawn as a line at any angle. Observers get it in the ObserverBatch as players' bodies, classic steps and turns suppressed; players' bodies meet it where it is and may share its tile. `IsActive` stays players', so combat is classic. A walking NPC's body is capped at 1.35x walk, under the client's run pose (1.4x), and GTUO's gliding walkers take a diagonal step at the same pace as a straight one (server `ab85afc5b`, GTUO `55352ff`; Captain: they broke into sprints every few seconds, "running should only occur if the NPC has a good reason"). Cost, one bot in a crowd of ~330: the shard's CPU 6.2% of a core against 6.1% without; the player's download 50 KB/s against 13 . Updates (netcode.json): SlowNpcs, a third of a player's rate (20 Hz near, 10 far; sim `ec00cfc`, server `5e594fa90`, client `e6f5475a3`, Protocol.BatchSlow), a fighting NPC at full rate to observers within NpcCombatFullTiles (4; server `0f146551e`). The Captain's rampage through the x4 crowd (Logs in build-check/push): walking with 100-120 on screen, 27-33 KB/s down (batches 15-19), shard 5-8% of a core; the mob at its peak (190-270 on screen), 70 KB/s (batches 52, at full rate within any range then), 14-16%, GTUO up to 118 ms a second, Tempers 64 of it (its confusion scan's sight checks, fixed: GTUO `a8c7cc5`) | The Captain: "works well". Local only |
| 4.24 | **Weapon trails** (sim `87c8a3e`, server `33548005b`, client `6c2764458`; TODO 44) *(Captain, 2026-10-18: "an in-game animated realtime sweeping arc precisely on the pixels the swing is affecting ... a filled arc ... that's the 'real blade' and the character sprite animation and visible real weapon are just decor")*. `[WeaponTrails on|off` (any player; `Configuration/Mordhuo/weapontrails-all` turns it on for everyone, for tests). Each tick the server records every releasing blade as `CheckHit` placed it (`MordhuoZones`: angles about the aim, reach to the tip, release progress, live, contact) and sends them at the end of the combat tick (`Protocol.Zones`, 25 bytes a blade) to those who asked and can see the attacker. The client (`MordhuoZones`, `UltimaBatcher2D.DrawTriangle`) draws each as a filled arc over the world when the attacker's sprite reaches that tick (others are drawn behind the server), fading over 450 ms: strikes fan across their arc at chest height (36 px above the feet), stabs grow with the thrust, overheads come down in the air in the vertical plane of the aim from the shoulder (red while live, with the ground covered at chest height beneath), contact white. Heights are drawn (the hit model has none): the arcs show where it lands, the overhead's fall is its timing. Each tick draws only what the blade newly covered, so the older part fades behind it (client `2470f43a8`, after the Captain's first look: *"the strike one has more of a gradient look, the other two should as well"*): a stab's newly reached band, the overhead's ground once, fading inward. Every slice is drawn at the attacker's feet as the sprite stands that frame (client `1fcb4f0b8`; pinned to the server's place on its tick, trails fell far behind a moving fighter, the Captain's own most) | Built; strikes seen by the Captain (2026-10-19: "look ok, I even see drags/accels represented"), the stab and overhead fade awaiting his look. Local only |
| 4.23 | **Mounted strikes at the cursor; the gallop skids; arenas flag no one** (sim `b098daa`, server `4566b4ce1`) *(Captain, 2026-10-18: "basing strike zone on 'last angle of horse movement' is far too difficult... link it back to position of mouse cursor relative to self, and then increase mount skid to stop... 1.5 tiles")*. **Aim:** `MountedSideStrikes` off by default (combat.json version 11 moves it there): a rider's strike aims at the cursor as on foot (no turn cap mounted), not square to the flank the horse last turned toward (4.18). **Skid:** with no input above its walk speed a ridden mount brakes by `MountBrakingDecel` 16000 and `MountFriction` 2000 (movement.json, sent to the client after the 24 earlier values; a peer without them brakes as on foot): a full gallop stops in 1.54 tiles, 0.37 s, against 1.20, 0.32 s before; from the walk down, as on foot. So the rider releases, skids on, turns the cursor onto the man and swings. **Arenas** (Captain: combat is permitted everywhere; guards, players and witnesses enforce the law): no longer a no-crime zone and nobody shows grey in one for it; only the dummies may be struck without a crime. Server and client go together (the skid is in the shared sim) | ⏳ Captain's test |
| 4.x | **Legs that walk while swinging** *(Captain's idea, deferred: "could get real janky")*. A swing pose glides the body as if on ice. Idea: draw the upper body from the swing frame and the legs from the walk frame, split at the waist. Each UO frame is a whole-body sprite, and every equipment layer would need the same split; the waist line moves per frame and direction, and robes and skirts cross it. Careful route: build the composite **offline first** in `tools/animsheet.py` (a waist line per direction, swing × walk frames), judge the sheets by eye, and only then teach the client to draw it | Idea |

**Balance rule:** whether an attack connects is the player's doing (timing, spacing, reach, aim);
UO's hit and miss rolls are gone. Tactics, weapon skill and gear set damage as they always did.

### Phase 4b — NPC and monster AI for realtime combat *(planned 2026-10-10, not started)*

Goal *(Captain)*: NPCs and monsters that know the new movement and combat, use it well, and scale
with their difficulty. Once that's dialled in, a real server can be populated.

**Today:** NPCs keep ModernUO's tile AI. Their autoswing at a realtime player becomes a realtime
attack (4.3d), and their bow shots aimed arrows (4.30, the first of 4b.8), but they don't space, parry, feint or
move in continuous space.

**Principles:**
- **Same inputs as players.** The AI acts only through the player command path (attack press,
  release, feint, parry, held block, throw, movement input). It gets no shortcuts on timing, reach
  or stamina.
- **Same information as players.** It reads only what a player could see: position, facing, the
  animation group and frame (the tell), stamina it could infer. It never reads internal state
  ("this windup is a feint") before the screen shows it. Reactions go through a per-tier delay
  with jitter.
- **Directive 5:** the top tier plays like a strong human, never frame-perfect, so a better
  player always has a way to win.
- **Only fights a realtime player can see run the full realtime brain.** Fights out of sight use
  classic UO combat (rulings below); idle NPCs stay on tile AI, with a hand-off at the activation range (performance; single-threaded loop).

**Difficulty profile** (an `ai.json` with `[AIReload`; tier from the creature type, with stats as
a fallback):
- reaction time and jitter
- parry rate and timing accuracy (only with a weapon or shield in hand)
- dodge use (4.8)
- feint, morph, combo and chamber use
- feint-reading chance
- spacing discipline, aggression, stamina management
- group tactics

Tiers, roughly:
- **Fodder** (rats, mongbats): lunges, no parry.
- **Brutes** (orcs, trolls, ogres): big telegraphed blows, rare parries.
- **Skilled** (brigands, guards, fighters): parries, combos, spacing.
- **Elite and bosses:** read feints, chamber, use special attacks.

**Slices:**

| # | Slice |
|---|---|
| 4b.1 | **NPC movement on the controller** (absorbs 2.9's sparring bot): AI writes movement inputs into a server-side `MovementController`. Steering on top of the sim: seek and arrive, strafe, keep a distance, slide around bodies. ModernUO's tile pathfinding stays for long routes. Snapshots to observers, thinned with distance |
| 4b.2 | **Perception and action API, panel feed:** the brain's view (opponent phase and tell, reach of both sides) and its intent and reaction timers, shown live in the panel |
| 4b.3 | **Melee brain v1, humanoids:** spacing at the edge of its own reach versus the opponent's, attack choice by range and arc, reactive parry after the reaction delay, stamina management, retreat |
| 4b.4 | **Difficulty profiles and tier mapping** for the arena humanoids; an `[AIDuel` command (NPC vs NPC) and headless batch duels to measure win rates per tier |
| 4b.5 | **Advanced:** feints, morphs, combos, chambers, held block, throws, picking weapons back up; reading feints |
| 4b.6 | **Groups:** attack tokens (how many may attack one player at once, by tier), flanking into the rear blind cone, not blocking each other with solid bodies |
| 4b.7 | **Creatures:** an inventory of monster attack animations (like §8.9; groups differ per body), per-body windup and contact frames, reach and body radius by size, beast behaviour (backstep or dodge instead of a parry), special attacks with tells (a breath cone, a tail sweep) |
| 4b.8 | **Ranged and casters:** arrows as dodgeable projectiles (the throw ballistics), cast tells interrupted by a flinch. Ties into Phase 5's spells |
| 4b.9 | **Scale, then populate:** the CPU budget per tick with many engaged NPCs, snapshot bandwidth in crowds, then pre-T2A spawns. Needs an internet host, and 2.8 plus combat prediction first |

**Rulings (Captain, 2026-10-10):**
- **Simultaneous attackers: UO's default, which is no cap.** Every aggressor attacks. Balance
  later if it's overwhelming, so 4b.6 builds the token mechanism with "unlimited" as the default.
- **Parrying needs gear, for everyone.** A beast parries only if it carries a weapon or shield;
  otherwise it can't, and dodges or backsteps instead. Some brutes carry gear. Likewise an
  empty-handed player can only punch and can't parry. *(Check against the current code: the
  fists profile may allow a parry today. Fix in 4b.3.)*
- **All fights are realtime:** NPC vs NPC, monster vs NPC, monster vs monster. That replaces
  4.3d's "NPC-vs-NPC stays classic". **Confirmed for performance:** the full realtime AI runs
  only where a realtime player can see the fight; out of sight, fights use classic UO combat to
  save resources, switching over as a player comes into view.
- **Difficulty tiers are computed from creature stats** (hits, damage, skills, armor, fame),
  with thresholds in `ai.json` and per-type overrides only where the numbers mislead.
- **Archery and spellcasting: TBD.** Not yet tried in play; 4b.8 waits for that.

### Phase 5 — Reintegrate pre-T2A systems

Spells and projectiles, NPC/monster AI on the new combat, healing, status effects, mounts (if
compatible with the movement model), inventory, trade, persistence.

---

## 6. Open Questions

1. **Parry and block poses:** group 30 frame 1 for every weapon for now (the kryss read badly on
   frame 0); per-weapon poses where needed. EmoteSalute was liked but drops to the peace stance.
2. **Mordhau values compiled into the game** (not in its data), standing in with guesses or
   measurements: the armor speed rule, `QueueWindow` / `RecoveryQueueWindow` sizes (combo queue
   200 ms in recovery), the default `GlanceDamageModifier` (0.6), the riposte defaults (69 % from
   the ogre), shield raise, recovery, speed and drain factors, `MissTwiceStaminaCostMultiplier`,
   `ActiveParryStaminaCost`, braking deceleration. Each can be measured in Mordhau as the stamina
   values were.
3. **`ComboFeintWindow`** (0.075 s) may be a cutoff before release, as `MorphWindow` turned out to
   be; applied as "the first 75 ms of a combo" for now.
4. **Tap threshold** for the parry: 200 ms. To tune in play.
5. **Weapon mapping and armor tiers** (§8.6): the mapping is in use (Weapon Table); armor tiers and
   hit locations wait for 4.4.
6. **NPC combat beyond melee swings:** archers, spellcasters and AI behaviour in the new model
   (Phase 5).
7. ~~**Dodge**~~ retired for the jump (4.37), 12 stamina as measured in Mordhau.
8. **Aimed magery** (4.7): missile speeds; whether casting tells need more than the pose; NPC casters.

## 7. Risks

1. **Readability.** The isometric view shows less of a swing than Mordhau's camera. Telegraphs
   must come from the original animation, timing and sound.
2. **Latency against parry timing.** Movement is predicted and reconciled; combat starts and
   reactions (your swing, knockback, flinch) still arrive a round trip late. Fine on one machine;
   an internet host needs prediction for them and an artificial-latency test (2.8).
3. **Animation data.** The original animations have few frames per action. Frame-precise control
   over few frames limits how fine timing windows can be.
4. **Engine depth.** Tile movement runs through ModernUO's AI, pathfinding, spells and regions.
   The hybrid position (§4) contains this: those systems keep their tile.
5. **Licensing.** ModernUO is GPL-3.0; ClassicUO BSD-2. UO's art and data are proprietary, and
   code licences grant no rights to them; the same goes for anything extracted from Mordhau's
   files and the sprite sheets made from UO art. Personal, non-distributed use; publishing needs
   the Captain's explicit go (the publication rule).

---

## 8. Combat and Controls Design

Began as the Captain's brainstorm (2026-10-10) and now holds the design and his rulings. Most of
it is built: §5 Phase 4 says which slice built what; §9 lists every value.

### 8.1 Goal

Mirror Mordhau's melee mechanics as closely as UO's isometric view and fixed sprite animations
allow:

- the attack phases: windup, release, recovery
- combos, reach (weapon length) and stamina drain
- parries and ripostes

UO weapons are matched to the closest Mordhau weapon and take that weapon's numbers, scaled to
UO's world (§8.6).

### 8.2 Controls

| Input | Action |
|---|---|
| **Right mouse, held** | Move toward the cursor, **starting the moment the button goes down** (classic UO feel) |
| **Right mouse, released after a short hold** | **Parry** (war mode): a release within 200 ms of the press. Needs a weapon or shield in hand; not with a bow or crossbow. Works from idle, a recovery, a feint or out of a windup (4.15); not in a release |
| Right mouse, released after a long hold | Stop moving. No parry |
| **Tab** | War mode on and off. The combat bindings apply only in war mode |
| **Left mouse, tap** | **Light strike** (war mode). During a windup it morphs, during a release it queues a combo. Bare-handed: a swinging punch (wheel down an overhand, wheel up a straight punch). With a **bow or crossbow**: **draw** (hold to stay at full draw and aim; release to loose toward the cursor), 4.7. Over an item on the ground, a **drag** picks it up instead (4.15) |
| **Mouse wheel up** | **Stab** (war mode) |
| **Left mouse, hold then release** | **Charged heavy strike** (war mode): charges while held, fires on release. Slower and stronger. Kept by ruling (§8.3) |
| **Mouse wheel down** | **Overhead** (war mode) |
| **E** | **Pick up** the item under the cursor into the backpack (UO's own pickup: pixel-precise hover), any mode: on the ground (1.75-tile reach) or **in an open container** (bag, chest, corpse); not from one's own pack or anything worn. Paced to the server's lift interval (500 ms, `Mobile.ActionDelay`): a press that comes too soon waits for it, so spamming E collects at exactly the server's top speed. With nothing under the cursor: **shove** (not built yet; peace mode too, to clear doorways) |
| **R** | With a shield that can hold a block (heater, kite, round types): **hold** to raise a held block (1.5 s; let go first to cancel), **press** again to lower it. With **empty hands**: a **fist block**, up in 150 ms and held while R is down, stopping punches only (4.10). Otherwise **throw**: a buckler, or with no shield the weapon in hand |
| **G** | **Drop** the item in hand (weapon first, then shield): it bounces and settles |
| **F** | **On foot, any mode: shove** toward the cursor: the nearest person within 1.1 tiles and 90° goes down for 3 s (4.5). **In the saddle: couch** the weapon (war mode, a mount at 70 % of its full gallop or faster, a couching weapon: spear, pitchfork, halberd, large battle axe, bardiche, short spear, war fork, war mace, shepherd's crook; 0.75 s to lower); F again lifts it (4.20) |
| **W A S D** | Move screen-up, left, down and right *(Captain, 2026-10-10: cursor-relative keys were confusing in rapid turns)*. While any is held, facing stays on the cursor, so a move away from it is a backpedal (80 % speed) and one across it a strafe; neither can sprint (60° cone) |
| Keys and mouse together | Combine freely: each adds a direction |
| **Q** | **Feint** (war mode): aborts an attack still winding up or charging, lets a bow's draw down, or **breaks a cast off** (reagents lost by how far it got, 4.7). The windup plays backwards to stance over the time it took, and no new attack starts until it's back. Costs 10 stamina (Mordhau's flat feint cost) |
| **Space** | **Jump** (any mode, on foot or mounted): half a second in the air on the momentum it took off with, over anyone in the way, for 12 stamina (4.37). Not mid-attack, parry, block or flinch |
| **Enter** | Opens and closes the chat line, so WASD doesn't type into chat. ClassicUO's `Profile.ActivateChatAfterEnter`, switched on automatically |
| **Shift** | Run with the cursor close to the character, or with W alone (the cursor far away runs anyway, as in UO) |
| **Ctrl** | Crouch while standing: EmoteBow frames 1–3 played in 150 ms, frame 3 held, played back out on release. Moving drops it (no crouched walk frames). Other players see it (snapshot flag, 2.5) |
| ~~Left click while moving: autorun~~ | **Off.** Left click is the attack button. May return on another key |

Consequences, accepted by design:

- **No running parry.** A parry needs a release, a quick tap and another release. A player who
  is moving must stop, tap and release.
- **A quick tap moves a little.** Movement starts on the button-down, so a parry tap shows a
  sliver of movement before the parry fires. That's fine.
- **Ease-in softens it.** Movement accelerates into full speed rather than starting at full
  speed, so the sliver stays small. This is the same momentum model as the skidding stop (§4),
  run in the other direction.
- **Facing** *(Captain's ruling, 2026-10-10)*. Moving, the character faces its velocity, so
  turns sweep round. Standing still, it turns to face the cursor, in war or peace mode. Holding
  any of W A S D keeps it facing the cursor while moving, which is what makes backpedal and
  strafe possible. An attack also holds facing on the aim. The sprite shows the nearest of its 8 facings, with a 10° margin at the boundaries.
- **War mode carries the combat bindings** *(Captain's ruling, 2026-10-10)*. Left click in UO
  also selects, uses and targets. Left-click attacks and the right-release parry apply only in
  war mode (Tab). Peace mode keeps UO's normal clicks, and right mouse only moves.

### 8.3 Attacks

- **Attack types: strike, stab, overhead** *(Captain, 2026-10-10)*: left click strikes, wheel up
  stabs, wheel down makes an overhead. The sprites support all three for every weapon (§8.9).
  Each takes its windup, release, recovery, damage and stamina cost from the matched Mordhau
  weapon's strike or stab figures; the overhead uses the strike figures until tuned otherwise.
- **Charged attacks stay** *(Captain's ruling, 2026-10-10)*: a left-click tap is a light strike;
  holding charges a heavy strike that fires on release. Not in Mordhau, but it suits this engine.
  **Mordhau parity is a starting point, not the goal**: the design optimises for UO's engine
  and isometric play, and will deviate wherever that plays better.
  - A wheel notch has no hold, so stab and overhead can't charge on the wheel. If they should,
    they need held keys as well.
- **Uppercut / underhand: deferred.** Left click and both wheel directions are taken. It could
  be built later by playing a strike or overhead backwards (§8.9).
- **Swing direction from mouse movement doesn't carry over.** Mordhau and similar games attach a
  marker to the cursor and take the swing direction from the last mouse motion. Here the mouse
  steers movement, so that model conflicts; discrete binds per attack type replace it. Revisit
  if a spare input turns up (for example the WASD direction at the moment of the click).
- **Phases** map onto the original swing animation frames (§8.9). Damage can land on any tick of
  the release whose frame has reach (4.2c), checked against reach and arc in continuous space.
- **Combo:** an attack pressed during a release is queued and starts the moment it ends,
  skipping recovery, with the sheet's (longer) Combo windup; a press early in recovery chains
  too; presses during a windup are dropped, so double clicks don't queue (4.3c).
- **Feint (Q):** cancel during windup or charge, at a stamina cost; the windup reverses to
  stance and locks out attacks until it settles (§8.2). Built in Phase 4 slice 1.
- **Morph:** another attack input during a windup or charge switches the attack type, until
  150 ms before release, for 7 stamina (4.3a, 4.3c).
- **Facing** follows §8.2: hit arcs and parries point the way the character faces.

### 8.3a Bodies, shove and hit precision *(Captain, 2026-10-10)*

- **Bodies are solid** (built in 4.2b). UO lets you walk through people for a stamina cost so
  doorways can't be blocked; MORDHUO uses solid circles instead, which you slide around.
- **F shoves, in peace mode too** *(built 2026-10-17, 4.5; F, Mordhau's kick key, not E as first
  planned: Captain)*: the person in front **goes down**, and someone lying down can be **stepped
  over**, which is how a blocked doorway is cleared. ~~E shoves: the body in front is pushed a short
  way, sliding around whatever is behind it~~ was the first plan; the Captain wants them on the
  floor (2026-10-17).
  - **No cascade, for now.** The Captain floated a shove that passes on, weakening, to whoever
    the pushed body runs into, then asked whether it's feasible. It is: the server owns every
    position, so it could solve the chain each tick, pushing each next body at reduced strength
    (for example half). The costs are that every body in the chain is corrected against its own
    client's prediction (visible rubber-banding beyond a couple of people) and that crowds
    behave like a rugby scrum. My recommendation: build the single shove first. If a pinned
    door-blocker (crowd behind them) turns out to matter in play, add one level of hand-off,
    not an open chain.
- **Hit precision.** Today a hit is ground-plane geometry: the target's body circle overlapping
  the blade's dangerous outer half, anywhere in the arc, at any moment of the release.
  - *Literal pixel overlap* of the blade sprite against the defender's sprite is possible (the
    server could load the frames), but on an isometric screen pixels overlap with no sense of
    depth, so a blade passing behind someone's back would count.
  - *Better: blade traces taken from the sprites.* For each swing group, direction and frame,
    find the blade's tip and its midpoint in the weapon sprite (an offline tool, like
    `animsheet.py`), turn those into ground-plane positions, and scale them to the Mordhau
    length. A release then sweeps a real blade segment frame by frame. A strike crosses its arc
    from one side to the other and an overhead comes down in front, and a hit is that segment
    crossing a body circle, at that moment. This is what the animations show, and what Mordhau
    does with its weapon traces. Proposed as a later slice.

### 8.4 Parry and riposte

- **Parry** is a short window that opens on the right-button release. It blocks an incoming
  attack that lands inside the window, from the front arc. Raised while a blow is on its way, it
  stays up until that blow lands or is abandoned (4.15).
- **Parry arc** *(Captain's ruling, 2026-10-10)*: a parry covers the front and both sides but
  fails against a blow from a sharp rear angle. Unlike Mordhau, whose parry stops rear attacks,
  UO's camera lets you see behind you, so being flanked should cost something. It works like a
  classic backstab bonus, and in a 1-against-3 fight the defender has to keep anyone from getting
  directly behind.
  - **Starting value:** a rear blind cone of about 90° (more than 135° off the facing). Tuned in
    play.
  - **Measured from the continuous facing angle, not the 8-way sprite octant.** The sim's facing
    is an octant today; Phase 4 adds the exact angle (the aim at rest or while strafing, velocity
    while moving).
  - The attacker's position relative to the defender decides it, so movement and spacing win
    flanks, which fits Directive 5.
- **Riposte:** attacking right after a successful parry, or out of a held block, gives a 69 %
  shorter windup (4.2c, 4.3f).
- **Held block** (R, shields that allow it): raised over 1.5 s, held until R is pressed again;
  blocks every blow from outside the rear blind cone without timing, for the block drain, and
  wears the shield (4.3f). **A block, not a parry** (4.11): the blow bounces off as if it struck a
  wall and the attacker is knocked back hard. It is lowered by R, a punch, a blow from behind that
  gets past it, a broken guard or a broken shield; not by a shove. No stamina regen while it's up
  (as in Mordhau). A shield also improves the tap parry (its negation; kite and round shields
  widen the window).
- **Fist block** (R with empty hands, 4.10): up in 150 ms, held while R is down, stops punches
  only. Empty hands can't parry (4.9).
- **Jump** (Space, 4.37, in place of 4.8's dodge): movement only; it avoids a blow only by leaving its reach or arc.
- **Missed parry** has a recovery and stamina cost, so spamming parries doesn't pay. *(Captain,
  2026-10-10)*: like the feint, a missed parry locks out another parry until it settles.
- **Chambering is in** *(Captain, 2026-10-10, reversing the earlier "out")*: Mordhau's mirrored
  3D direction becomes "same attack type" (4.3a). **Accels and drags** come from camera rotation
  and stay out, unless a substitute shows up in playtesting.

### 8.5 Stamina

UO's Stamina stat is the pool. Misses, feints, morphs, blocks and dodges spend it; hits refund
some (below). **At 0 stamina** (4.12b, Mordhau's rules): a guard that can't pay its drain breaks
and the blow lands; any blow that lands disarms (the weapon first; a shield only while in use);
a punch also stuns. A held shield freezes regen, as sprinting does.

**Running pauses stamina regen** *(Captain's ruling, 2026-10-10)*, as in Mordhau: no drain,
just no recovery while running. Swings drain stamina per attack, as above.

**Regen waits 1.5 s** after anything that touched stamina: a release or parry, any spend, a run,
and taking damage, which restarts the wait even mid-regen *(Captain, 2026-10-13)*. Supersedes the
measured 2 s / 1 s below. A mount's walk regenerates; its gallop doesn't.

**Stamina economy, Mordhau's** (`37f2f8f81`; the Captain found regen outpacing continuous
swings). From the game files: attacking is free; a **miss** costs `MissStaminaCost` (the sheet's
Miss Cost) when the release ends; a **hit refunds** `HitStaminaReward` (`BP_MordhauWeapon` 10;
the lighter weapons override it to 5: dagger, short sword, cleaver, quarterstaff, training sword,
axe, rapier, short spear, war axe, battle axe); a parried attack costs the attacker nothing.
**Regen** waits 1.3 s after the *last activity* (attack, parry, feint, stamina spend), so
continuous fighting never regenerates, then gives `StaminaRegenPerTick` 6 % of max per tick.
Mordhau's tick rate (`StaminaRegenTickRate`) is compiled into the game; the Captain measured it (below). Also in the game but not modelled
yet: `MissTwiceStaminaCostMultiplier` (consecutive misses cost more) and `ActiveParryStaminaCost`.

**Calibrated against Mordhau by the Captain** (2026-10-10, `210075cc8`):

| Measured in Mordhau | Applied |
|---|---|
| Longsword strike and stab whiffs cost 8 each; combo whiffs keep draining | Matches the miss cost |
| Regen starts 2 s after the last swing or parry (3 s after pressing a strike) | `StaminaRegenDelayMs` 2000, counted from the end of the release or parry; recovery doesn't hold it |
| Regen fills 25 %/s (empty to full in 4 s) | 6 % every 240 ms |
| Sprinting freezes regen; it resumes 1 s after | `SprintRegenDelayMs` 1000 |
| A whiff into a wall costs 4 | `WorldMissStaminaFactor` 0.5 (Mordhau's own field); a wall within reach along the aim counts |
| An idle parry costs nothing; a parry pressed during one's own swing costs 10 | Already so: that's a feint into a parry, at Mordhau's flat feint cost of 10 (`FeintStaminaCost`). No one was attacking the Captain, so blocks weren't measured. From the files: a block drains the attacker's `StaminaDrain` − the defender's negation, clamped 4–20 (`BlockStaminaClamp`); against the dummies' broadswords (Bastard Sword, 18) a longsword parry costs 6 |
| Morphs | Built later: 7 stamina (the sheet's Morph Cost), 4.3a |

*Superseded first version:* **Regeneration** (`cef93354e`): pre-AOS UO regains one point per 7 s, far too slow once attacks
cost stamina (the Captain ran dry and couldn't swing). Realtime players regenerate
`StaminaRegenPercentPerSecond` of max stamina (20 %, full in about 5 s; my guess, since Mordhau's
regen tick rate isn't in its files) starting `StaminaRegenDelayMs` after stamina was last spent
(1300, Mordhau's `StaminaRegenDelay`). Both are in `combat.json`.

**Exact costs come from the Mordhau reference (§8.6).** None are assumed here.

### 8.6 Reference data and weapon mapping

- **Source:** Mordhau weapon-stats sheet, provided by the Captain:
  a private spreadsheet.
  Downloaded with the Captain's approval on 2026-10-10, as **`ref/mordhau-weapons-2026-10-10.csv`**
  (tab `gid=0`, 5,786 bytes). Work from the copy, not the live page.
- **What it holds:** 29 melee weapons, each with a **Swing** table (rows 3–31) and a **Stab**
  table (rows 36–64). Per weapon and attack type:
  - damage against **head, chest and legs** at four armor tiers (none, light, medium, heavy)
  - **Windup**, **Combo** (the windup when chaining), **Release**, **Recovery**, all in ms
  - **Length** in cm
  - **Miss Cost**, **Feint Cost** (10 for every weapon), **Morph Cost** (7 for every weapon),
    **Stamina Drain** (what a parried hit costs the defender) and **Drain Negation** (how much
    of that this weapon cancels when it's the one parrying)
- **Ranges seen:**
  - windup 400–725 ms
  - combo 550–950 ms
  - release 325–525 ms
  - recovery 700 ms for every weapon except the Maul's swing (900 ms)
  - length 45–180 cm
  - stamina drain 13–24, drain negation 6–13
- **Not in the sheet:** stamina pool and regeneration, movement values, shields, and bows and
  crossbows. Most came from the game's own files since (§8.7, 4.3e) and from the Captain's
  measurements (§8.5).
- *Superseded:* an early light/heavy proposal, replaced by strike, stab and overhead, with charging
  kept for the strike (§8.3).
- **Armor tiers and hit locations, proposed:**
  - armor tier by material: no armor = none, leather = light, studded/ringmail/bone = medium,
    chain/plate = heavy. To tune.
  - Mordhau's three locations against pre-AOS UO's: head ← helm and gorget; chest ← chest and
    arms; legs ← legs and gloves.

**Weapon mapping — the draft now in use** (the Weapon Table shows the live values; where the draft
offered two, Cutlass took the Falchion, Scimitar the Messer, Axe the Heavy Handaxe and Hatchet the
Axe; the Captain kept the double axe on the Battle Axe). Closest Mordhau weapon by type, size and
handedness:

| UO weapon (arena list) | Mordhau weapon | Note |
|---|---|---|
| Dagger, Butcher Knife, Skinning Knife | Dagger | |
| Cleaver | Cleaver | |
| Broadsword | Bastard Sword | One-handed in UO. The Captain floated the Greatsword, which is two-handed in Mordhau |
| Longsword, Thin Longsword | Longsword | |
| Viking Sword | Arming Sword | |
| Katana | Bastard Sword | |
| Cutlass, Scimitar | Falchion / Messer | Pick one each |
| Kryss | Rapier | |
| Short Spear, War Fork | Short Spear | |
| Spear, Pitchfork | Spear | |
| Axe, Hatchet | Axe / Heavy Handaxe | |
| War Axe | War Axe | |
| Battle Axe, Double Axe, Two-Handed Axe | Battle Axe | |
| Large Battle Axe | Pole Axe | |
| Executioner's Axe | Exec Sword | Closest heavy executioner's weapon |
| Pickaxe | Heavy Handaxe | Mordhau's pickaxe is not in the sheet |
| Club, Mace | Mace | |
| War Mace | Eveningstar | |
| Hammer Pick | Warhammer | |
| War Hammer, Maul | Maul | |
| Quarter Staff, Gnarled Staff, Black Staff, Shepherd's Crook | Quarter Staff | |
| Bardiche | Bardiche | |
| Halberd | Halberd | |
| Bow, Crossbow, Heavy Crossbow | — | Ranged; not in the sheet |

Unused Mordhau entries: Short Sword, Training Sword, Estoc, Billhook, Greatsword, Zweihänder.

### 8.7 Movement and stamina rules

**Captain's rules (2026-10-10):**

- **Swinging slows movement.** Built: winding up and releasing caps speed at 60 % of walk speed,
  no sprint, facing held on the aim and locked once released (`SwingMoveModifier`). A flinch
  slows the same way.
- **Armor weight slows movement; other gear does not.** Only worn armor counts toward the speed
  penalty. Weapons, packs and carried items don't. In UO terms: the summed `Weight` of equipped
  armor pieces sets the penalty, and UO's existing overweight/stamina rules for carried load are
  left as they are. *Not built yet* (with 4.4).

**Mordhau reference values found online (searched 2026-10-10, approved).** All community
sources; none official, and some may predate later patches:

| Value | Finding | Source |
|---|---|---|
| Max stamina | 100 for every character; no way to raise it | Weapon-stats guide (magicgameworld) |
| Regen start | Regen starts after about **5 s** of standing, walking or crouching, stamina before health. Running, taking damage or any stamina action stops it; jumping prevents it starting. *Superseded by the game files: stamina 1.3 s, health 4.5 s (below)* | Mordhau Wiki (Combat), via search |
| Regen rate | **Not found** (no per-second figure anywhere) | — |
| Stamina gains | +10 for landing a hit, +25 for a kill. Perks: Second Wind +3 per hit, Fury refills on a kill | Mordhau Wiki (Combat, Perks), via search |
| Parry drain | Attacker's Stamina Drain minus the parrying weapon's Drain Negation, e.g. Zweihänder vs Zweihänder: 20 − 13 = 7 | Weapon-stats guide; matches the sheet's columns |
| Armor speed | A full heavy loadout costs **about 20%** of movement speed (may predate Patch 21) | Mordhau Wiki (Armor), via search |
| Armor rule | Patch 21: **the two heaviest armor pieces set total speed**, whatever their slots | Mordhau Wiki (Patch 21), via search |
| Base walk/sprint speed, acceleration | **Not found** | — |
| Speed while swinging | **Not found**; only the per-weapon turn cap is described | Weapon-stats guide |

The Mordhau Wiki (fandom) refuses automated fetches (HTTP 402), so its figures above come from
search-result excerpts, not the pages themselves.

**Values from the game's own files** (Phase 1, 1.6, 2026-10-10). Read with
`tools/mordhaupak.py` from the local install the local Steam install of Mordhau (read-only,
Directive 7):
- The paks are version 11, unencrypted, and stored uncompressed: 28,087 files in
  `pakchunk0`.
- Extracted assets and property dumps are in `ref/mordhau-extract/`.
- A cooked blueprint stores **only values it overrides**. Anything left at its C++ default
  (max stamina, braking deceleration, the stamina regen tick rate) isn't in the assets.

`BP_MordhauCharacter` (movement and stamina):

| Property | Value | Meaning |
|---|---|---|
| `MaxWalkSpeed` | **308** cm/s | Base movement speed |
| `WalkAcceleration` | **1650** cm/s² | Ease-in: 0 → 308 in ~0.19 s |
| `SprintModifier` | **1.8** | Sprint = 554 cm/s |
| `SprintAcceleration` / `SprintTimeToReachMaxSprint` | 200 cm/s² / **0.96** s | Sprint builds up over about a second |
| `PartialSprintModifier` / `PartialSprintAcceleration` | 1.175 / 1650 | Intermediate sprint stage |
| `BackpedalModifier` | **0.8** | Moving backwards is 20 % slower |
| `MaxWalkSpeedCrouched` | 270 cm/s | |
| `GroundFriction` / `BrakingFrictionFactor` | **3.5** / 1.0 | Braking friction (velocity-proportional part of stopping) |
| `MaxAcceleration` | 6000 cm/s² | Engine cap |
| `ChasingModifier` / `MinTimeToStartChasing` / `MaxAngleToChase` | 1.8 / 0.5 s / 57° | Pursuit speed-up |
| `DodgeDuration` / `DodgeCooldown` | 0.375 s / 0.15 s | |
| `StaminaRegenDelay` | **1.3** s | Regen starts 1.3 s after the last stamina use (the wiki's "5 s" is health) |
| `StaminaRegenPerTick` | **6** | Tick rate not overridden; health ticks every 0.25 s (`HealthRegenTickRate`) |
| `StaminaOnKill` / `HealthOnKill` | 25 / 25 | |
| `JumpStaminaCost` | 10 | |
| `HealthRegenDelay` | 4.5 s | |
| `KnockbackParry` / `KnockbackFlinch` / `KnockbackClash` | 450 / 325 / 400 | |
| `TankArmorSpeedFactor` | 0.3 | A special mode's armor factor, not the normal armor rule |

`BP_Longsword` attacks (named `AttackInfo` structs; fields shown only where overridden):

| Attack | Windup | Release | Combo windup + | Feint lockout | Stamina drain | Miss cost | Miss recovery |
|---|---|---|---|---|---|---|---|
| `StrikeAttack` | 0.56 s | 0.50 s | 0.15 s | — | 19 | 8 | 0.55 s |
| `StabAttack` | 0.615 s | 0.35 s | — | 0.35 s | 18 | 8 | 0.55 s |
| `SecondStrikeAttack` (alt grip) | 0.54 s | 0.50 s | — | 0.375 s | 19 | 8 | 0.40 s |
| `SecondStabAttack` (alt grip) | 0.55 s | 0.35 s | 0.225 s | — | 17 | 7 | 0.40 s |

`BlockStaminaNegation` 13. These broadly match the spreadsheet; it looks a patch or two
older. **Every Mordhau weapon blueprint can be read the same way** when Phase 4 needs exact
figures.

**Still not found:** the armor speed rule (computed in code; the community figure is ~20 % for
full heavy, two heaviest pieces count), the speed slowdown while swinging (the `TurnCaps`
structs hold turning limits, not speed), max stamina (code default; the community says 100),
and braking deceleration (Unreal's engine default is 2048 cm/s², unverified for Mordhau).

**UO scale, adopted** (`TileCm`): Mordhau walk 308 cm/s against UO walk 2.5 tiles/s gives
**1 tile ≈ 123 cm**. At that scale UO's run (5 tiles/s ≈ 615 cm/s) lands near Mordhau's sprint (554),
Mordhau's walk ease-in becomes ~13.4 tiles/s², and weapon lengths become tiles: Longsword
105 cm ≈ 0.85, Spear 180 cm ≈ 1.46. To confirm in play.

**Scaling caveat:** Mordhau's values are in centimetres for a first-person 3D body. UO's tile
scale (§8.6) converts distances; feel is still tuned by eye in play. The numbers keep the
values sane; they don't replace tuning.
- **Scaling:** Mordhau's lengths are 3D distances; UO reach is measured on the isometric ground
  plane. A conversion factor is set once, from tile size, and applied to every weapon.
- **Directive 5 applies:** UO weapon skill, Tactics and gear adjust the Mordhau baseline within
  narrow bounds. Timing and spacing decide fights.

### 8.8 High and low attacks — brainstorm, not scheduled (2026-10-10)

The Captain's idea, with the open problem: a high/low parry needs a visible tell, or the
defender is only guessing.

**What the sprites offer.** Each UO weapon plays one swing group (ModernUO `WeaponAnimation`).
The body itself has six melee swing groups, though: 9 Slash1H, 10 Pierce1H, 11 Bash1H,
12 Bash2H (overhead chop), 13 Slash2H (wide swing), 14 Pierce2H (jab), all 7 frames
(`ref/spritesheets/`; ClassicUO's names for 10 and 11 are misleading). Their windups differ visibly:
arms raised for the overhead, wound to the side for the wide swing, drawn back for the jab.
That difference is the tell.

**Checked:** every weapon is drawn for every swing group, and the blade follows the hands
(`ref/spritesheets/katana-in-every-swing.png`). With the katana, the 2H overhead (12) and wide
swing (13) read plausibly, while the jab (14) mostly hides the blade. Swing mixes are viable,
but each pairing has to be judged by eye.

**Splicing** (windup from one group, release from another) is technically easy: the crouch
already overrides group and frame for the body and its equipment together. Whether it looks
right is a question for the eye.

**Recommendation: keep the parry free of high/low and make "high/low" a choice of attack type.**
(The parry does have a horizontal limit: none from a sharp rear angle, §8.4.)
- Mordhau's parry has no height. Its depth comes from feints, morphs, combos and timing, not
  from guessing where a blow lands. A guessing game without readable tells would break
  Directive 5.
- Instead, each weapon gets two attack shapes from its body groups, for example:
  - **wide:** a broad arc, can be ducked by a crouch
  - **overhead:** a narrow arc that hits a crouching target, slower
- The defender's choice is then parry, duck, step back or sidestep. Each is answered by a
  different attack, and the windup shows which one is coming.
- **Possible inputs:** a crouching attack is the low or sweeping one. Alternatively, the scroll
  wheel picks the shape, as Mordhau's alternative binds do for stab and overhead.

### 8.9 Attack animation inventory (2026-10-10)

What the body sprites offer each Mordhau action, judged frame by frame on the sheets in
`ref/spritesheets/` (`attack-*` native, `swings-<weapon>` borrowed). All six swing groups have
7 frames. Contact frames are where the weapon is extended.

| Mordhau action | One-handed | Two-handed | Contact frames | Notes |
|---|---|---|---|---|
| **Strike** | 9 Slash1H: diagonal cut, over the shoulder to waist height | 13 Slash2H: wide side-to-side sweep | 3–4 / 3–5 | Native for swords, axes, polearms. Borrowed by mace and kryss (9) and by war hammer, staff and spear (13): all read well |
| **Stab** | 10 Pierce1H: drawn to the hip, straight thrust | 14 Pierce2H: lowered level, two-handed thrust | 3–4 | Native for kryss and spear. Borrowed: katana and broadsword make clean sword thrusts; staff and halberd excellent; war hammer a passable shove; mace and battle axe weak (short reach) |
| **Overhead** | 11 Bash1H: raised high, smashed down in front | 12 Bash2H: raised two-handed, chopped down and forward | 4–5 / 4 | Native for maces and staves. Borrowed by katana and kryss (11) and by battle axe, halberd and spear (12): all read well |
| **Underhand / uppercut** | none | none | — | Deferred (no input left, §8.3). Could be built by playing a strike or overhead backwards (low to high), which the client already does for backpedalling |
| **Kick** | 31 Wrestle (unarmed punch/shove) | same | 4–6 | Shove on E, planned (4.5) |
| **Parry / held block** | 30 "Turn", frame 1 held | same | — | In use (4.2, 4.3f); EmoteSalute drops to the peace stance |
| **Flinch / stagger** | 20 GetHit, 5 frames | same | — | In use for flinches (4.2) |
| **Throw** | 11 Bash1H frames 0–3 windup, 4–6 follow-through | 12 Bash2H | — | In use (4.3f) |
| **Combat stance** | 7 StandOnehandedAttack | 8 StandTwohandedAttack | — | Single-frame war stances |

**So:** strike, stab and overhead exist for every weapon, using the 1H family (9/10/11) or the
2H family (13/14/12). The weapon's own swing stays its strike or its native type. Short heavy
weapons (mace, battle axe) stab poorly; their stab could be weaker, or replaced by a shove.

---

## 9. Configuration reference

Both files live in `repos/ModernUO/Distribution/Configuration/Mordhuo/` (untracked, local).
They're written with defaults on first start and on each load (new fields appear at their
defaults). Edit, then `[MovementReload` / `[CombatReload`. **A value in the file beats a new code
default:** change the file when a default changes.

**`movement.json`** (units in `sim/Mordhuo.Sim/MovementParams.cs`): `WalkSpeed`, `RunSpeed`,
`WalkAccel`, `RunAccel`, `BrakingDecel`, `Friction`, `TurnFriction` (milli-tiles, per second or
per second²); `FacingHysteresisDegrees`, `MinFacingSpeed`; `BackpedalModifier`,
`SprintConeDegrees`; `SwingMoveModifier` (speed while attacking or flinching); `BodyRadius`; `JumpMs`,
`MountJumpMs`, `JumpCooldownMs`, `JumpStaminaCost` (4.37); `MountSpeedModifier`, `MountSprintMs` (a mount's walk to
gallop, on an ease-in-out), `MountTurnStillMs`, `MountTurnGallopMs`, `MountCrashMs`, `MountCrashShare` (4.17).

**`combat.json`**, by group:

| Group | Keys |
|---|---|
| Scale and reach | `TileCm`, `BodyRadiusCm`, `ArmReachCm`, `MountedReachFactor` (1.25: a rider's swing, 4.34), `ReleaseReach` (per swing group, per frame), `GlanceDamageModifier`, `GlanceArcShare` (0.03: contact within this share of either end of a strike's sweep glances, judged where the blade meets the body: reduced damage, bounces off; stabs and overheads never glance), `GlanceSound` (every glancing blow's thump), `NpcMinReachTiles`, `StrikeArcDegrees`, `StabArcDegrees`, `OverheadArcDegrees` |
| Weapons | `Weapons` (UO class → Mordhau profile), `Profiles` (per Mordhau weapon: strike, stab, overhead timings, length, costs, refund, drain, negation, `CanCombo`, `TurnCapDegreesPerSecond`), `FallbackProfile`, `ProfileVersion`, `TurnCapScale` |
| Parry dummy | `ParryDummyWindupShare` (how far through an incoming windup it commits, 0.35: early enough to fall for a katana's morph), `ParryDummyWindowMs` (its own parry window, 515; 0: the players'), calibrated together at touching range so the 650 ms and slower strikes are too soon; `ParryDummyHoldMarginMs` (-1: ParryDummyWindowMs; 0 or more: holds its parry until that long past the expected contact); `GoodAccelShare`, `GoodDragShare` (0.2 each: an accel landing in the first fifth, or a drag in the last fifth, of the span in which the attack can land, a strike's sweep, an overhead's hitting span, a stab's whole release; the GM parry dummy lets these through and parries every other blow); ParryDummy.cs, GmParryDummy.cs |
| Charge, feint, morph, combo, riposte | `ChargeFullMs`, `ChargeMaxHoldMs`, `ChargeDamageBonus`, `FeintStaminaCost`, `FeintMinMs`, `MorphStaminaCost`, `MorphExtraMs`, `MorphCutoffMs`, `MaxMorphTotalMs`, `RecoveryQueueWindowMs`, `ComboFeintWindowMs`, `RiposteWindupReduction` |
| Disarm, stun, fumble | `DisarmSpeedTilesPerSecond`, `DisarmLockoutMs`, `StunMs`, `FumbleMs` |
| Release timing | `ReleaseSweep`, `StabStartShare`, `StabExtendFraction`, `StrikeSweepFraction`, `OverheadHitStart`, `OverheadHitEnd`; per attack `StopOnHit`. A strike sweeps right to left across the aim, as UO's right-handed art does, except on the facings the client draws mirrored (north, right, east: up-right, right, down-right on screen), where it sweeps left to right; fixed as the release begins (`SweepsLeftToRight`) |
| Magery | `CastGroup`, `CastLastFrame`, `SpellMissileSpeeds` (spell class → tiles/s), `SpellFlightHeightCm` (110: a missile flies straight from this height to this height above the click, 4.29), `SpellMissileRangeTiles` |
| Archery | `Ranged` (UO class → draw, release, recovery, speed, animation frames), `ShotLaunchHeightCm`, `ShotAimHeightCm` (110: centre mass, above the tile or the feet of the body aimed at, at its height), `ShotMaxRangeTiles` (18, UO's view range; 12 until 2026-10-23, profile version 12), `ShotLandPastTiles` (4.0: a player's shot passes `ShotAimHeightCm` over the tile aimed at and comes down this far beyond it, 4.32), `ShotBodyHeightCm` (180: every body meets an arrow from its feet to this height, whatever the creature), `ShotReboundShare` (0.05: a shot or thrown item striking a wall falls from it, knocked back at this share of its speed), `ShotMaxFlightMs`, `ShotRecoverChance` (4.29) |
| NPC archers (4.30) | `NpcAimSpreadDegrees` (6: an NPC archer's aim spread, one standard deviation across and up and down, at Archery 0), `NpcAimSpreadDegreesGm` (1.5, at 100; in proportion between), `NpcLeadShare` (0.8 of the target's motion led), `NpcBlockedRetryMs` (500: with no clear arc, it looks again after this long) |
| Misses and obstacles | `StrikeMissRecoveryMs`, `StabMissRecoveryMs`, `OverheadMissRecoveryMs`, `WorldMissStaminaFactor`, `WorldHitSound`, `TreeHitSound`, `KnockbackWorldCmPerSecond` |
| Fists | `FistStrikeGroup`, `FistOverheadGroup`, `FistStabGroup` (the three punches; timings in `Profiles.Fists`) |
| Parry, chamber, clash | `ParryWindowMs`, `ParryHoldsAgainstWindups`, `ParryMaxHoldMs`, `ParryRaiseMs`, `ParryMissRecoveryMs`, `ParrySuccessRecoveryMs`, `ParryBlindConeDegrees`, `ParryGroup`, `ParryFirstFrame`, `ParryLastFrame`, `ChamberWindowMs`, `ChamberSameType`, `ChamberFlashHue`, `ClashWindowMs`, `ClashAngleDegrees`, `ClashFlashHue`, `RipostesClashOnlyWithRipostes` |
| Flinch and knockback | `FlinchBaseMs`, `StrikeFlinchModifier`, `StabFlinchModifier`, `OverheadFlinchModifier`, `FlinchGroup`, `FlinchLastFrame`, `KnockbackFlinchCmPerSecond`, `KnockbackParryCmPerSecond` |
| Shields, held and fist block | `FistBlockRaiseMs`, `FistBlockRecoveryMs`, `FistBlockGroup`, `FistBlockFirstFrame`, `FistBlockLastFrame`, `BlockSound`, `FistBlockSound`, `KnockbackBlockCmPerSecond`, `Shields` (UO class → negation, clamp, `CanHoldBlock`, parry window bonus), `ShieldBlockRaiseMs`, `ShieldBlockRecoveryMs`, `ShieldBlockStaminaDrainFactor`, `ShieldBlockWearPerHit`, `ShieldBlockGroup`, `ShieldBlockFirstFrame`, `ShieldBlockLastFrame` |
| Throw and drop | `ThrowWindupMs`, `ThrowRecoveryMs`, `ThrowRangeLightTiles`, `ThrowRangeHeavyTiles`, `ThrowLightStones`, `ThrowHeavyStones`, `ThrowMinRangeTiles`, `ThrowHeightCm`, `ThrowAngleDegrees`, `BodyHeightCm`, `ThrowDamageFactor`, `ThrownShieldDamageMin`, `ThrownShieldDamageMax`, `ThrownBlockDrain`, `DropHeightCm`, `DropSpeedTilesPerSecond`, `DropUpTilesPerSecond`, `DropSpreadDegrees`, `DropBounces`, `DropRestitution`, `DropFriction` |
| Stamina | `StaminaRegenDelayMs`, `SprintRegenDelayMs`, `StaminaRegenPercentPerTick`, `StaminaRegenTickMs`, `BlockStaminaClampMin`, `BlockStaminaClampMax`, `StaminaCostScale` |
| Reach, arena and tools | `PickupRangeTiles`, `ArenaRadiusTiles`, `TelemetryPort`, `DebugHits` |

**`netcode.json`** (2026-10-14, §11): how movement reaches other players. Written with defaults on
first start; `[NetcodeReload` re-reads all but the tick rate.

| Key | Default | Does |
|---|---|---|
| `TicksPerSecond` | 60 | The simulation's rate, 30 or 60, read at startup only. Clients take it from Welcome. 60 everywhere since 2026-10-14 (Captain: "60hz everywhere for now, i'll upgrade droplet if it becomes an issue") |
| `ObserverBatches` | true | Protocol 6's one batch per client per tick. False: every player's full snapshot to every observer every tick, as protocol 5 did, and none of the rules below |
| `SuppressIdle` | true | A player whose state hasn't changed isn't repeated, only refreshed every `HeartbeatMs` |
| `HeartbeatMs` | 1000 | That refresh. Keep it well under the client's 2.5 s drop (`MordhuoRemoteMovement.DropAfterMs`) |
| `NearRangeTiles` | 5 | Within this (UO's square range) a player is near: updated every tick |
| `FarEveryTicks` | 2 | Beyond it, at most one update every this many ticks: at 60 Hz, 60 near and 30 far |
| `SuppressClassicMoves` | true | Drop the engine's step and turn packets between MORDHUO players (`Mobile.SuppressMovementUpdate`) |

**Load-test accounts** (`db`, `lb` or `cam` and four digits, player level only) are deleted with
their characters by `[PurgeTestAccounts`, or once at startup by an empty file
`Configuration/Mordhuo/purge-test-accounts`, which then saves and removes itself (done 2026-10-14:
151 local, 73 on the droplet). `[save` after the command.

**`loadtest.json`** (load tests only, `LoadTest.cs`): while it exists, standard zombies
(`ZombiesPerPlayer` per MORDHUO player online, at most `Max`) are kept within `Radius` of `X`,`Y` on
Felucca, and load-test characters (named "Bot …") there are healed, restored and resurrected every
half second. `ParryDummy` puts "a load test parry dummy" at the centre (`GmParryDummy` makes it a GM
one) and `BotWeapon` arms the characters with a weapon type (e.g. Katana). Delete the file and the
zombies and dummy go. Never leave it on the droplet.

**`modernuo.json`**: `mordhuo.netStatsCsv` (default False) records `MordhuoNetStats` once a second
from startup; `[NetStats on|off` does the same at runtime, and `[NetStats` alone shows the last 10 s.

---

## 10. Deployment *(2026-10-11)*

| Piece | Where | Notes |
|---|---|---|
| Server | DigitalOcean droplet (its IP is in `deploy/serverinfo.txt`), DNS `server.mordhuo.com` (A record, must stay **DNS only**: a proxied record resolves to Cloudflare, which does not carry port 2593) | Ubuntu 26.04.1 LTS (upgraded from 24.04 by the Captain), 1 vCPU, 961 MB RAM, 2 GB `/swapfile`, 24 GB disk |
| Player client | `deployclient/MORDHUO/` → zipped → `website/mordhuo.zip` | Native `mordhuo.exe`, aimed at `server.mordhuo.com:2593` (§2) |
| Website | <https://mordhuo.com>, Cloudflare Pages | `website/`: one link to the zip. The domain and DNS are on Cloudflare (`deploy/cloudflare.txt`) |
| Admin client | `adminclient/MORDHUO/` | The Captain's copy of the player package |
| Local test shard | unchanged (§5 Phase 0): `127.0.0.1:2593`, client `repos/ClassicUO/bin/Release/net10.0/cuo.exe` | Development continues here |

### The droplet

- **Access:** `ssh root@<droplet IP>` with `deploy/mordhuo_sshkey.txt`. The key has a passphrase, so
  agent sessions use the Windows OpenSSH agent (service `ssh-agent`, key added once by the Captain
  with `ssh-add.exe`) and Windows' own OpenSSH `ssh.exe` / `scp.exe` with
  `-F NUL -i deploy\mordhuo_sshkey.txt -o IdentitiesOnly=yes -o UserKnownHostsFile=deploy\known_hosts
  -o BatchMode=yes`. `-F NUL` because Windows ssh rejects the user's `~/.ssh/config` over its
  permissions. **Every action on the droplet is stated and approved first** (Captain, 2026-10-11).
- **Firewall:** `ufw`, incoming denied except 22/tcp and 2593/tcp. The panel's telemetry port (2594)
  stays local to the droplet and unreachable, as intended: the panel is a local tuning tool.
- **Software:** git; ICU, libdeflate, libargon2, tzdata from Ubuntu; .NET SDK 10.0.401 from
  Microsoft's `dotnet-install.sh` in `/usr/share/dotnet` (Ubuntu's own SDK was 10.0.112, older than
  ModernUO's `global.json` floor of 10.0.201), linked from `/usr/local/bin/dotnet`, with
  `/etc/dotnet/install_location`.
- **Layout** (all owned by the system user `mordhuo`, no login shell):
  ```
  /opt/mordhuo/
  ├── uodata/                     15 data files, 268 MB (below)
  ├── build.log                   last server build
  └── mordhuo/                    git archive of dist/ (the repo is private: uploaded, not cloned)
      └── repos/ModernUO/         upstream at d857f03b6 + patches/modernuo, built release linux x64
          └── Distribution/       server; Configuration/, Saves/, Data/Pathfinding/*.swb
  ```
- **Data:** only what the server reads, Felucca only: `tiledata.mul`, `map0LegacyMUL.uop`,
  `staidx0.mul`, `statics0.mul`, `MultiCollection.uop`, `artLegacyMUL.uop`, `Cliloc.enu`, `prof.txt`
  and the 7 house-part `.txt` files. No `stadif*`: map patches are off for client 7.0.114. The other
  facets are defined but have no files, so startup warns `map1.mul was not found` and the like;
  harmless.
- **Config** (`deploy/server/modernuo.json`): listener `0.0.0.0:2593`; `serverListing.address`
  `<droplet IP>` (the IP, not the DNS name: resolved once at startup, and no DNS dependency);
  auto-detect off; auto account creation on, **2 accounts per IP**; client verification off;
  mount stamina off; `world.useMultithreadedSaves` False (one vCPU). Pathfinding prebake was
  chosen yes at the first start: it bakes missing `.swb` caches once (memory peaks above 1 GB,
  covered by swap), then only loads them.
- **World:** fresh, not the local save. Expect a wipe before the real launch. A first start of stock
  ModernUO generates nothing: 0 items, 0 mobiles, so no doors, signs, vendors or spawns until staff
  generate them. Which generators suit pre-T2A is an open decision (Admin Primer, item 2).
- **Live since 2026-10-12 04:33 UTC (10-11 evening, Pacific):** service enabled and running, `server.mordhuo.com:2593` reached
  from the dev machine. UDP 12000 (ModernUO's ping server, for the latency figure on the server list) opened
  by the Captain the same night.
- **Never wait for an autosave to update or restart the droplet** (Captain, 2026-10-23: "don't wait
  for autosave ... these delays aren't worth it to preserve server state - player progression is so
  rapid and death resets it, so preserving that by delaying server restarts is not worth the time").
  `droplet-update.sh` and `set-settings.sh` stop at once by default; whatever changed since the last
  autosave is lost (a stop doesn't save). `MORDHUO_WAIT_AUTOSAVE=1` brings the wait back, and is used
  only if the Captain asks for it. (Before 2026-10-23 the scripts waited unless `MORDHUO_NOWAIT=1`.)
- **Pushed to GitHub 2026-10-23 ~01:50 UTC**, at the Captain's word: `dist` `e04fb99`, GTUO joins the repository (`e163d42..e04fb99`; GTUO.md Ruling 33). Not yet on the droplet as a `dist` update (no server change in it).
- **Docs-only deploy, 2026-11-03 13:30 Pacific**, at the Captain's word ("deploy again"): no server, client or sim change since the update below, so the droplet was left running and no client was rebuilt. `dist` gained `FEATURELIST.md` (published from now on, scrubbed), the water panel's shipped presets (`tools/water-presets/`) and the refreshed `MORDHUO.md` (the Deploy procedure). The Captain keeps torpedo damage at 156 (300 % read as four times) until battles show what it should be.
- **Last update: 2026-11-29 01:45 UTC** (17:45 Pacific, 11-28), at the Captain's word ("lower MaxConnections ... commit and deploy asap", then 64), stopped at once (the shard had been down since a clean stop on 11-25 06:25 and could not start: `io_uring_setup` ENOMEM, see the gotcha below), up first try (NRestarts 0), built with `MORDHUO_PROFILING=true`: `dist` `eef9b58` (fork `3ba4e2cff`): `MaxConnections` 64, `network.maxBufferSlabs` default 8 (the droplet's pinned 128 removed by the script's settings argument, and the local shard's by hand). No reboot (the droplet is shared). No client change: player package unchanged. The local shard rebuilt, left stopped as found.
- **Previous update: 2026-11-06 00:53 UTC** (16:53 Pacific, 11-05), at the Captain's word ("deploy"), stopped at once (down 00:47-00:53, NRestarts 0, voice reconnected), built with `MORDHUO_PROFILING=true`: `dist` `632a49d` (**pushed to GitHub**, `1158ffc..632a49d`): **crowds with a ceiling** (GTUO `f6c3a59`, GTUO.md 11m: `TownCap` 450, `MaxFighting` 250, `PursueTiles` 9, `FightPerceptionTiles` 14, a lost target let go after 2-6 s, `HeatCap4`/`5` 12/20, rationed route searches, blocked-step back-off; the droplet's `director.json` is empty and `townsfolk.json` sets none of them, so the new defaults hold there), and the boat fixes waiting since 11-03: server `c3f60a85d` (a periscope's spyglass carries its boat's heading), `230089aef` (the tillerman answers "help"), `40d0e3e08` (the monitoring feed reports each arrow loosed), `aefce9320` (purple potions from a flying deck: see BOATS.md before relying on it); client `6600c5dd3` (riders drawn on their boat's clock: no crew rubber-banding; the spyglass turned from its Amount; camera-mode names) and `3fdbfe9f0` (camera-mode zoom eases). Player package (`website/mordhuo.zip`, 8.7 MB, scan clean), admin and local clients rebuilt: players need the new package. The local `assemblies.json` lines (GTUO, Stage) were set aside for the export and put back. Changelog and `website/index.html` rebuilt (upload: the Captain's).
- **Previous update: 2026-11-03 21:42 UTC** (13:42 Pacific), at the Captain's word ("deploy"), stopped at once (down 21:36-21:42, NRestarts 0, voice reconnected, no exceptions), built with `MORDHUO_PROFILING=true`: `dist` `0adac5d` (**pushed to GitHub**, `31305db..0adac5d`): **New Boats, the next round** (server `cabcc730f`, client `f53a75ee8`, sim `fa67868`; BOATS.md): hull damage survives a restart (`Saves/Mordhuo/boat-hulls.json`), "damage control" as an alias of "repair" and repairs eating 50 wooden planks (100 planks put in each existing boat's hold once, 1 boat on the droplet; shipwrights sell boards), a torpedo exploding on land does 100 to everyone within 5 tiles, and boats pitch along their keel with the sea's slope. Player package (`website/mordhuo.zip`, 8.7 MB, scan clean), admin and local clients rebuilt. The local `assemblies.json` lines (GTUO, Stage) were set aside for the export and put back. Changelog and `website/index.html` rebuilt (upload: the Captain's).
- **Previous update: 2026-11-03 21:03 UTC** (13:03 Pacific), at the Captain's word ("deploy"), stopped at once (down 20:57-21:03, NRestarts 0, voice reconnected, no exceptions), built with `MORDHUO_PROFILING=true`: `dist` `6b90f9e` (**pushed to GitHub**, `03e2691..6b90f9e`): **New Boats B4-B6** on the droplet (server `6aa3baa05`, client `7ad5c98f5`, sim `fa67868`; BOATS.md): torpedoes (156 a hit, 40 tiles, seen by every client along the run), flight and the plank drop (a drowning sends the ghost to the nearest shore, the body floats), diving with the hidden boat and a lowerable periscope, players logged out aboard carried with the deck, and bobbing on the waves under each client's own sea. Player package (`website/mordhuo.zip`, 8.7 MB, scan clean), admin and local clients rebuilt. **MORDHUO.md, GTUO.md and BOATS.md are published in `dist/`** from this deploy on, scrubbed of private details; the export also gained the water panel's shipped presets (the next one carries them) and, from the next, FEATURELIST.md. The local `assemblies.json` lines (GTUO, Stage) were set aside for the export and put back. Changelog and `website/index.html` rebuilt (upload: the Captain's).
- **Previous update: 2026-11-03 05:25 UTC** (21:25 Pacific, 11-02), at the Captain's word ("settle docs and deploy"; and "don't forget we added boat deeds to the genarena chests so that may require server update"), stopped at once (down 05:19-05:25, NRestarts 0, voice reconnected, no exceptions), built with `MORDHUO_PROFILING=true`: `dist` `03e2691` (**pushed to GitHub**, `1d82561..03e2691`): **New Boats** B1-B3 on the droplet for the first time (server `14816b469`, sim `d763848`; BOATS.md: riding a deck without snapping, "I have the bridge" and horse steering, gliding and bobbing, spoken orders sailing smoothly, coal, the east-pier shipwright, hulls that arrows and spells batter, cripple and sink, "repair"; `boats.json` `Enabled` true by default; the six deeds and 1,000 coal reach the arena's bandages chest at its next restock or opening) with GTUO `e8b6214` (the `[Gtuo` panel's Boats page). **The sea** (4.43, client only, `72078fe55` to `36309a438`): player package (`website/mordhuo.zip`, 8.7 MB, scan clean), admin and local clients rebuilt; `tools/waterpanel.py` added to the export. The local `assemblies.json` lines (GTUO, Stage) were set aside for the export and put back. Changelog and `website/index.html` rebuilt (upload: the Captain's).
- **Before it: 2026-10-30 20:05 UTC** (13:05 Pacific), at the Captain's word ("go ahead and deploy"), stopped at once (down 19:59–20:05, NRestarts 0, voice reconnected), built with `MORDHUO_PROFILING=true`: `dist` `05c18d5` (**pushed to GitHub**, `cb3f757..05c18d5`; no change in the fork, sim or client) with GTUO `681ded4` (and `5f38c9a`, `b877d57`): the town takes sides by regard (`RegardJoinFactor`), a lord's stand-down carries like a shout, the raised are known as raised, bystanders keep clear of every fighter (`FightClearTiles`, `FightReachTiles`), a townsperson's mood names its target (the talk grammar and prompt; the droplet's broker on the dev machine restarted with them), go-homes no longer judged deaths, the town held at 1,000 living people (`PeopleMax`; the droplet came up at 771 people, 475 dead), `ChatEnabled` removed (GTUO.md 11l, `tuning/OBSERVE.md`). The local `assemblies.json` lines (GTUO, Stage) were set aside for the export and put back. No client change: player package unchanged. Changelog and `website/index.html` rebuilt (upload: the Captain's).
- **Before it: 2026-10-28 21:43 UTC** (14:43 Pacific), at the Captain's word ("deploy"), stopped at once (down ~21:36–21:43, NRestarts 0, voice reconnected), built with `MORDHUO_PROFILING=true`: `dist` `7a667a2` (**pushed to GitHub**, `b815b87..7a667a2`, then `cb3f757`, the README; server `a2309d9d4`, client `03010e14a`: 4.39, the casting pose ending with the cast, Q in peace mode) with GTUO `db1d022` (unchanged). The detached `droplet-update.sh` run was started by the Captain by hand: Claude Code's auto-mode permission check refused it as a production deploy, where earlier deploys had passed (an allow rule or manual mode would avoid it). Player package (`website/mordhuo.zip`, scan clean: players need it for Q in peace mode), admin and local clients rebuilt; changelog and `website/index.html` rebuilt (upload: the Captain's).
- **Before it: 2026-10-28 19:23 UTC** (12:23 Pacific), at the Captain's word ("deploy"), stopped at once (down 19:17–19:23, NRestarts 0, voice reconnected), built with `MORDHUO_PROFILING=true`: `dist` `81bd3da` (**pushed to GitHub**, `26b9152..81bd3da`, then `b815b87`, the README's Chronicle; no server change in the fork, sim or client) with GTUO `db1d022` (and `9d15428`): one verdict per death for the crowd, the wanted level, the witnesses and the Chronicle; the tax told as a feeling; every attack's cause in the trace; names that are also words answer when said to them; a new life's murders begin a new story; the wanted level cleared on the death event (GTUO.md 11j, 11k). The local `assemblies.json` lines (GTUO, Stage) were set aside for the export and put back. No client change: player package unchanged. Changelog and `website/index.html` rebuilt (upload: the Captain's).
- **Before it: 2026-10-28 16:06 UTC** (09:06 Pacific), at the Captain's word ("deploy"), stopped at once (down 15:59–16:06, NRestarts 0, voice reconnected), built with `MORDHUO_PROFILING=true`: `dist` `26b9152` (**pushed to GitHub**, `aa83f13..26b9152`; server `b1dc1b41b`, `3a82e65e7`, `d2fac9aff`; sim `e1a5c2f`; client `a3de71a6d`): the couched point a corridor held through its hits, couched from 50 % and striking from 60 % (`combat.json` version 14 moved itself), the couch and trample zones in weapon trails, trails on for everyone at login; GTUO `d91801a`: the paper at once and townsfolk reading eight editions a UO day, the muggers' cut as news, killers named in stories. **Player package rebuilt** (`website/mordhuo.zip`, 8.9 MB, scan clean: players need it for the couch and trample zones), admin client rebuilt; changelog and `website/index.html` rebuilt (upload: the Captain's).
- **Before it: 2026-10-28 07:16 UTC** (00:16 Pacific), at the Captain's word ("deploy"), stopped at once (down 07:10–07:16, NRestarts 0, voice reconnected), built with `MORDHUO_PROFILING=true`: `dist` `aa83f13` (**pushed to GitHub**, `2236555..aa83f13`), GTUO `076e944`: the Chronicle first in, first out (300 entries), and its editor folding events into stories (GTUO.md 9.3). The criers came back from the save. No client change. Changelog and `website/index.html` rebuilt (upload: the Captain's).
- **Before it: 2026-10-28 06:45 UTC** (23:45 Pacific, 10-27), at the Captain's word ("deploy"), stopped at once (down 06:39–06:45, NRestarts 0, voice reconnected), built with `MORDHUO_PROFILING=true`: `dist` `2236555` (**pushed to GitHub**, `758451d..2236555`; server `6c0ab3077`, `25d853f59`): the Britain Chronicle, a blessed newspaper every player is given on login (`ChronicleBook`), `MordhuoRules.PlayerDied`, `MordhuoGifts`. GTUO `87ea7b3`: influence (GTUO.md 8.8), the dead and ghosts, followers on a scale of menace, the Chronicle with gossip over days away and the town criers Tobias and Wenna by the two banks (placed on start, GTUO.md 9.3). No client change: the player package is unchanged. Changelog and `website/index.html` rebuilt (upload: the Captain's).
- **Before it: 2026-10-27 21:02 UTC** (14:02 Pacific), at the Captain's word ("deploy"), stopped at once (down 20:56–21:02, NRestarts 0, voice reconnected), built with `MORDHUO_PROFILING=true`: `dist` `758451d` (**pushed to GitHub**, `2634f67..758451d`): the jump in place of the dodge (4.37; `movement.json`'s jump values written at their defaults, `JumpStaminaCost` 12), a standing mount's jump rears, mounts let go 15 s after dismounting (owned unridden mounts let go 15 s after the start, so stale follower slots came free), any spell in town (`mordhuo.townSpells` written True; the startup log: "town spells all"). Client side (the player package): jumps drawn with their shadow, the frozen half-fallen body fixed, ClassicUO's death screen off, the death watch (4.38). GTUO `a3f49e0` (unchanged). Player package (`website/mordhuo.zip`), admin and local clients rebuilt; changelog and `website/index.html` rebuilt (upload: the Captain's).
- **Before it: 2026-10-25 01:26 UTC** (18:26 Pacific), at the Captain's word ("add a standard horse vendor ... then update droplet and push dist if changed"), stopped at once (down 01:26–01:31, NRestarts 0, voice reconnected), built with `MORDHUO_PROFILING=true`: `dist` `2634f67` (**pushed to GitHub**, `528bf5a..2634f67`): the arena's stable master (4.36; on the droplet at (1479, 1620), behind its longer chest row's middle), the dummies planted and laid down the middle of the street by `Configuration/Mordhuo/arena-dummies` ("1485 1603 south", 4 old ones removed, the file gone), E equips from the pack (4.35; the server side, the client in the next player package), a rider's reach ×1.25 (4.34), townsfolk answering a beneficial spell and keeping clear of the dummies. GTUO `a3f49e0`.
- **Before it: 2026-10-24 20:27 UTC** (13:27 Pacific), at the Captain's word ("go ahead and push/deploy"), stopped at once (down about 6 minutes, NRestarts 0, voice reconnected), built with `MORDHUO_PROFILING=true`: `dist` `528bf5a` (**pushed to GitHub**, `ebb807b..528bf5a`; also pushed earlier the same day, client only: `ebb807b`, ground aims through the camera's zoom and the 4-tile hold at the view's edge, 4.33) with GTUO `0b9552c`: the wanted level; the dead leave fights; Incognito hides a player from grudge-holders, a monster's polymorph is a monster in the street; at level 0 and blue nobody joins against a player; death clears gray and red, a townsperson's murder makes red; muggers take only loose items from the pack (nothing worn or held, no bag or what's in one). Changelog rebuilt; the player package was already current (no client change since `ebb807b`).
- **Before it: 2026-10-24 14:38 UTC** (07:38 Pacific), at the Captain's word ("build that and push/deploy when able"), stopped at once (down about 6 minutes, NRestarts 0, voice reconnected), built with `MORDHUO_PROFILING=true`: `dist` `c2a1d18` (**pushed to GitHub**, `7d077ee..c2a1d18`; sim `2214d02`, server `2f09436d9`): a player's arrow passes chest height over the tile aimed at and comes down 4 tiles beyond (4.32, the ±1 snap of `be4241515` gone), every body person-height for arrows, arrows coming down into someone just before landing hit them, rooftop NPC archers step to the edge. GTUO `451a39a`: r2 as townsfolk.json's own dials, so the droplet's `director.json` was set back to `{}` after the start. Player package, local and admin clients rebuilt (the shared sim changed); changelog rebuilt; `website/` upload the Captain's.
- **Before it: 2026-10-24 13:41 UTC** (06:41 Pacific), at the Captain's word ("r2 is great, let's push all to droplet/website asap"), stopped at once (down about 6 minutes, NRestarts 0, voice reconnected), built with `MORDHUO_PROFILING=true`: `dist` `188befd` (**pushed to GitHub**, `673694d..188befd`; then `6982716`, the projectile shadow, client only, and `7d077ee`, the tuned dials and a first range-tolerance commit not yet deployed) with GTUO `c2f3c89`: aimed 3D archery and NPC archers (4.29, 4.30), lasting grudges and newcomers, a one-blow killing answered as murder, witnesses judged where the victim fell, 16 memories. The crowd tuning's r2 written into the droplet's `GTUO/director.json` (the old `{}` kept as `/root/director.before-r2.json`); since GTUO `451a39a` the same values are townsfolk.json's own, so the next update can clear it. Player package (`website/mordhuo.zip`, with the shadow fix 4.31) and `website/index.html` (the changelog with times) rebuilt; upload the Captain's. Local and admin clients rebuilt.
- **Previous update: 2026-10-23 20:42 UTC** (13:42 Pacific), at the Captain's word ("all good now, push/update"), stopped at once (no autosave wait; down 20:42–20:48, NRestarts 0, voice reconnected), built with `MORDHUO_PROFILING=true`: `dist` `673694d` (**pushed to GitHub**, `c2e4640..673694d`): the revised glance (4.28, sim `ab7e014`: a crash only at all but full gallop and less than 10° off perpendicular). The droplet's `movement.json` had `MountCrashShare` 900 written into it, which beats the new default: set to 980 by hand before the stop; `MountCrashAngleDegrees` 10 writes itself in on start. The new `droplet-update.sh` and `set-settings.sh` (no autosave wait) uploaded with it. Player package (`website/mordhuo.zip`) rebuilt (upload: the Captain's); admin, local and dev clients were rebuilt with it at 13:38 Pacific; changelog and `website/index.html` rebuilt. Before it, **2026-10-23 19:22 UTC** (12:22 Pacific), at the Captain's word, **without the autosave wait** (the first run waited; stopped at the Captain's "don't wait for autosave", and the scripts no longer wait at all, above; down 19:16–19:22), built with `MORDHUO_PROFILING=true`: `dist` `1de44ab` (**pushed to GitHub**, `093c56c..1de44ab`) with GTUO `36afdac` (4.28: horses glance off walls, `MountCrashOnImpact` 1 written into movement.json on start; doors toward the steering; area spells and fields on innocent NPCs; paralyzed townsfolk held; no health bars pulled while aiming; the unseen log). Player package (`website/mordhuo.zip`), admin, local and dev clients rebuilt (players need the new package for the glance: an older client crashes where the server glances, and is corrected); the README and admin guide brought up to date and pushed after it (`dist` `c2e4640`, `1de44ab..c2e4640`; no server change); changelog and `website/index.html` rebuilt (upload: the Captain's). The local shard was not restarted then; at 13:30 Pacific it was rebuilt and restarted with 4.28, and at 13:38 with the revised glance (sim `ab7e014`; on the droplet at 20:42 UTC). Before it, **2026-10-23 11:25 UTC** (04:25 Pacific), at the Captain's word, after the 11:20 autosave (down 11:20–11:25), built with `MORDHUO_PROFILING=true`: `dist` `093c56c` (**pushed to GitHub**, `c15e451..093c56c`) with GTUO `5bebaed` (riot cries tempered: `CryCrowdMax` 3 within `CryCrowdTiles` 10 per `CryCrowdMs` 4000, and `AttackedCryGapMs` held whoever the attacker; the `[Gtuo` slider page says its clicks apply at once; also `5f49abb` and `e425ad5`, broker-side). Client `17ba91840` (a war horse's rider rises with the rear, 4.17): player package (`website/mordhuo.zip`), admin, local and dev clients rebuilt; changelog and `website/index.html` rebuilt (upload: the Captain's). The local shard restarted with the same GTUO at 04:15 Pacific. Before it, **2026-10-23 01:34 UTC** (18:34 Pacific, 10-22), at the Captain's word, without the autosave wait (down 01:29–01:34), built with `MORDHUO_PROFILING=true`: GTUO `cfde9e4` (an idle player reconnecting stays idle, GTUO.md 6). `dist` unchanged, `e163d42`, nothing to push (GTUO stays out of it, GTUO Ruling 33). Before it, **2026-10-23 01:16 UTC** (18:16 Pacific, 10-22), at the Captain's word, without the autosave wait (down 01:11–01:16), built with `MORDHUO_PROFILING=true`: GTUO `d11df30` (idle is movement only: skill use, speech and turning don't count, GTUO.md 6). `dist` unchanged, `e163d42`. Before it, **2026-10-23 00:52 UTC** (17:52 Pacific, 10-22), at the Captain's word, **without the autosave wait** (the Captain's call; anything since the 00:40 autosave was lost), built with `MORDHUO_PROFILING=true`: GTUO `4f0faa2` (ghosts and idle players count as nobody: `IdleMinutes` 5, GTUO.md 6). `dist` unchanged, `e163d42` (the export found nothing new; already on GitHub), re-uploaded as the script needs. No client change. Before it, **2026-10-21 05:25 UTC** (22:25 Pacific, 10-20), at the Captain's word, after the 05:20 autosave (nobody on), built with `MORDHUO_PROFILING=true`: `dist` `e163d42` (4.27; **pushed to GitHub**, `f30bd40..e163d42`) with GTUO `2792dca` (HushTiles, ClearTiles, HushNames for filming; off while 0, as shipped). Player package (`website/mordhuo.zip`), admin client and local client rebuilt: players need the new package (lying bodies, no turning while down, the overhead). Changelog and `website/index.html` rebuilt, the page's intro and shard rules rewritten by hand (the generated readme block retired, `tools/changelog.py` skips it); upload: the Captain's. Before it, **2026-10-20 01:11 UTC** (18:11 Pacific, 10-19): GTUO `b8e2242`, at the Captain's word, without the autosave wait (`dist` unchanged, `f30bd40`, re-uploaded as the script needs; built with `MORDHUO_PROFILING=true`): the trace and the brokers' logs on the dev machine, leads that carry on and routes that skip shops, each townsperson offered only the actions it can take, townsfolk made inside the town region only (GTUO.md 11e). The droplet's broker on the dev machine was restarted for the new prompts, the per-townsperson actions and its log (`GTUO/llama/logs/droplet-*`). Changelog and `website/index.html` rebuilt (upload pending: the Captain's; `website/mordhuo.zip` unchanged, no client change). Before it, **2026-10-19 17:50 UTC** (10:50 Pacific): `dist` `f30bd40` (weapon trails 4.24, smooth NPCs 4.25, ghosts pass through 4.26; sim `ec00cfc`; **pushed to GitHub** at the Captain's word, `ae765dd..f30bd40`) with GTUO `7a68839` (pushing through crowds on foot, fewer stop for you and say why, townsfolk ignore dummy practice, `DensityFactor`, the chosen crowd as defaults, the temper scan fix: GTUO.md 11d), at the Captain's word, without the autosave wait, built with `MORDHUO_PROFILING=true`. `[SmoothNpcs` on there as locally (`Configuration/Mordhuo/smooth-npcs`); `netcode.json` took `SlowNpcs` true and `NpcCombatFullTiles` 4 by default; `director.json` left as it was (its values now the defaults). Player package (`website/mordhuo.zip`, upload pending: the Captain's) and admin client rebuilt: players on the old client see smooth NPCs' slow updates as every-tick ones, so they step until they update. Before it, **2026-10-19 01:23 UTC** (18:23 Pacific, 10-18): GTUO `d930f2e`, at the Captain's word, without the autosave wait (`dist` unchanged, built with `MORDHUO_PROFILING=true`, `director.json` left as it was): a persistent townsperson's persona outlives its death, and they come back home 10 minutes after being killed (GTUO.md 11d). No persistent townsfolk are placed on the droplet yet (0 attached). Before it, **2026-10-18 19:56 UTC** (12:56 Pacific): GTUO `a716c55`, at the Captain's word, without the autosave wait (`dist` unchanged, `ae765dd`, re-uploaded as the script needs; built with `MORDHUO_PROFILING=true`): the density study's fixes, fights in the street, tempers, the mood line, the armed citizenry, witnesses chasing muggers, the `[Gtuo` panel (GTUO.md 11d). The Captain's local `[Gtuo` settings went with it (`GTUO/director.json`: `PerPlayer` 100, `MaxWalkers` 1200, `SpawnPerSecond` 10, `RageFactor` 0.1; Captain: *"ragefactor 0.1 plays wonderfully"*), and the droplet's voice broker on the dev machine was restarted for the new talk grammar. Before it, **08:02 UTC** (01:02 Pacific): GTUO `7f5bcb3`, at the Captain's word, without the autosave wait (`dist` unchanged, `ae765dd`): a lead can start mid-conversation, fixed townsfolk walk along and back, shopkeepers never leave the shop. Before it, **07:37 UTC** (00:37 Pacific): GTUO `88fedf0`, a hotfix at the Captain's word (update the droplet), without the autosave wait: the attack loop between townsfolk that killed the local shard with a stack overflow (GTUO.md §11c) was on the droplet from 07:27; fixed there within ten minutes, nobody but the Captain on. Before it, **07:27 UTC**: `dist` `ae765dd` (mounted strikes at the cursor, the gallop's skid, arenas flag no one: 4.23; pushed to GitHub) with GTUO `db4dba4` (chats, lead and follow, muggers, talking shopkeepers, names, Lord Blackthorn, the goods tax); routes rebaked there (bake rules v3); player package (`website/mordhuo.zip`, upload pending: the Captain's), admin and local clients rebuilt for the skid. Before it, **2026-10-18 00:27 UTC** (17:27 Pacific, 10-17): `dist` `ef37264` (the `VendorTax` hook) with GTUO `11cbabd` (taking the throne: Lord British's and Mondain's, their Viceroys placed at startup), at the Captain's word, without the autosave wait, built with `MORDHUO_PROFILING=true`; voice reconnected through the dev-machine link by itself. **Pushed to GitHub** at the Captain's word (2026-10-18 00:40 UTC, `4feb600..ef37264`: the shove and punch knockdowns, creature knockdowns and grunts, `PressedAgainst`, `VendorTax`). Before it, **2026-10-17 23:38 UTC** (16:38 Pacific): `dist` `bbc6417` (the `PressedAgainst` hook), with **GTUO installed beside it for the first time** (GTUO `a329e6c`: the crowd, talkers, the Director; see GTUO on the droplet above), at the Captain's word, without the autosave wait, built with `MORDHUO_PROFILING=true`. A first run at 23:04 updated MORDHUO but GTUO's build failed (CS0006: its project references found no plain `ref/` assemblies in a `linux-x64` build) and the shard came up without it, as designed; GTUO now references `Distribution/`'s built assemblies. Routes baked on the droplet in 5.4 s; voice through the dev-machine link from 23:47. **Restarts: until further notice the Captain wants the droplet updated as soon as he asks, restarts included, without confirming first** (2026-10-17). Before it, **2026-10-17 19:25 UTC** (12:25 Pacific): `dist` `2463a38`, at the Captain's word: animals and monsters knocked down by HP left, knockdown grunts (4.22), wildlife ×3 (`pret2a.py`); stopped after the Captain's own 19:20 `[save`, built with `MORDHUO_PROFILING=true`. The Captain's `[ImportSpawners` of the wildlife file ran on the old build, just before the stop, so it loaded the ×1 file; it is to be run again on the new one. Player package and admin client rebuilt (`website/mordhuo.zip` upload pending). Before it, **2026-10-17 18:45 UTC**: `dist` `0a21763`, at the Captain's word: the shove on F, punch knockdowns, every knockdown 3 s, unhurt while down, stepped over, the parry queued for the rise (4.5, 4.21; combat.json version 10); after the 18:40 autosave, built with `MORDHUO_PROFILING=true`, world loaded with 11,080 mobiles. Not pushed to GitHub. Player package (`website/mordhuo.zip`, upload pending) and admin client rebuilt to match. 4.22 (creatures knocked down, grunts) came after it and waits for the next update. Before it, **2026-10-15 04:17 UTC** (10-14 evening, Pacific): `dist` `4feb600`, pushed to GitHub at the Captain's word: the GM parry dummy and the fast, gullible one (added to the arena at startup: (1485, 1621) and (1484, 1626)), good accels and drags, 3 % glances (`combat.json` migrated to version 9), strikes sweeping with the art on each facing, knockback keeping the facing; without the autosave wait, built with `MORDHUO_PROFILING=true`, no restarts. Player package (`website/mordhuo.zip`) and admin client rebuilt to match. Before it, 2026-10-14 20:22 UTC: `dist` `06f8ad7`, `netcode.json` at 60 Hz near / 30 far (the Captain's ruling), load-test accounts purged at startup. Before it, 19:51 UTC: `dist` `26643ca`, protocol 6 (the netcode study, §11), built with `MORDHUO_NUGET_AUDIT=false MORDHUO_PROFILING=true`; `maxAccountsPerIP` back to 2 and `netStatsCsv` off after the study. Restarted many times that afternoon for the study's sweeps (bot accounts `db0000`-`db0099` and their characters are on it). Clients older than protocol 6 get classic tile movement there. Before it, 2026-10-14 04:58 UTC (10-13 evening, Pacific): `dist` `939fa24` (point blank is a
  hit, side strikes by the last turn, couch knockdowns on foot, dummies fall, the crouch-pose fix),
  without the autosave wait (the Captain the only player); the first run failed at `git am` (see the
  gotcha below), down 04:42-04:58; full rebuild, no restarts. Before it, 04:05 UTC: `49770c2` (the
  carrot, trampling dummies), after the 04:00 autosave; build 39 s, no restarts; `combat.json` at version 6
  (the carrot on the dagger's profile, couchable, reach x1.25). Before it, 03:25 UTC: `8df133f`
  (mounted combat: couching, jousting, trample, knockdowns, the lance; version 5). Player package and
  admin client rebuilt to match each time.
- **Saves and rollback** (ModernUO's `AutoArchive`): the live save is `Distribution/Saves/`; each
  save moves the previous one to `Backups/Automatic/<timestamp>/`; hourly, past backups roll up into
  `Archives/{Hourly,Daily,Monthly}/*.tar.zst` (kept: 24 / 30 / 12; backup folders pruned after 30
  days). **Rollback:** `systemctl stop mordhuo`, `mv Saves Saves.before-rollback`, start manually
  (`sudo -u mordhuo env DOTNET_ROOT=/usr/share/dotnet ./ModernUO`): with no save it lists every backup
  and archive by date; pick one, wait for it to start listening, Ctrl-C, `systemctl start mordhuo`.
  **Never start the service with `Saves/` missing:** headless, the menu reads no answer and the
  server starts an empty world. A rollback also rolls back accounts. Everything is on the droplet
  only: no offsite copy yet.
- **Service:** `/etc/systemd/system/mordhuo.service` runs `Distribution/ModernUO` as `mordhuo`,
  starts on boot, restarts 10 s after a crash, and stops with SIGINT (the Ctrl-C path), with 180 s
  for a save already being written to finish. **A stop does not save**: `[save` in game first. `systemctl start|stop|restart|status mordhuo`; `journalctl -u mordhuo -f`
  for the console. Headless, so console prompts are fatal: the owner account was made by hand in a
  first manual start (`sudo -u mordhuo env DOTNET_ROOT=/usr/share/dotnet ./ModernUO`).

### Saves *(Captain, 2026-10-11)*

Both shards: `autosave.saveDelay` 20 minutes; `autoArchive.hourlyRetention` 168,
`dailyRetention` 0, `monthlyRetention` 0, `backupMaxAge` 7. Every save of the last 7 days is kept
(168 hourly archives × 3 saves = 504) and nothing older. A week of archives was estimated at about
1 GB on the droplet at the populated world's 8.7 MB save. **ModernUO does not save on shutdown.**
To change settings on the droplet: `deploy/server/set-settings.sh key=value ...` (upload to `/tmp`,
run as root): it edits `modernuo.json` and restarts at once (no autosave wait, above).

### Shard rules *(Captain, 2026-10-11)*

Settings in `modernuo.json`, read at startup (`Mordhuo/MordhuoRules.cs`), the same locally and on
the droplet:

| Setting | Value | Effect |
|---|---|---|
| `mordhuo.skillGainPerUse` | 5.0 | **Every attempt** a player makes at a skill, pass or fail, too easy or impossible, raises it by 5.0 if it's locked up: 20 uses from 0 to GM. Replaces UO's gain roll (Captain, 2026-10-11, after briefly ×100 then ×500 on the gain chance). The **700 total stays**: at the cap, skills locked down give up exactly the room needed; with none locked down, nothing is gained, so the locks are how a player picks a template. Creatures and pets keep UO's own gains. 0 restores UO's gains |
| `mordhuo.statCap` | 225 | A player's total stat cap, pre-T2A's (Captain, 2026-10-11: so a character has to choose; 300 briefly before that). Each stat may still reach 100 (`stats.statMax`); the stat locks decide which give way at the cap. Saved with each character, so it's set at login; a character above it keeps its stats until gains make a stat locked down give way |
| *(stat gains)* | — | **Every skill attempt raises each stat that skill trains by a point** (UO's StrGain, DexGain and IntGain per skill), at GM too, locked or not, with no roll and no wait (Captain, 2026-10-11). Stat locks, 100 per stat and the 225 total apply; at the total, a stat locked down gives way. UO's random stat roll is off for players |
| `stats.gainChanceMultiplier`, `stats.gainDelay` | 100, 00:00:00 | ModernUO's own settings for that random roll; they now reach only creatures and pets (6 s, then 3 s for players while tuning, before the rule above replaced the roll) |
| `mordhuo.resetSkillsOnDeath` | True | A player's death sets every skill to 0, in the practice arena too |
| `mordhuo.newbieStartingItems` | False | Pre-AOS UO newbied every item a character starts with (profession gear, gold, the candle), so it stayed with the ghost. Off: starting gear drops to the corpse like anything else (Captain, 2026-10-12). Characters made before this keep theirs newbied: `[global set LootType Regular where Item LootType = Newbied` clears it |
| `mordhuo.resetStatsOnDeath` | True | A player's death sets Str, Dex and Int to 10, UO's minimum (Captain, 2026-10-11) |
| *(removed)* `mordhuo.dummyGainCap` | — | Arena dummies teach like any other target (Captain, 2026-10-11) |
| `mordhuo.groundDecayMinutes` | 20 | How long an item left on the ground lasts before it decays (`Item.DefaultDecayTime`; UO's is an hour): dropped, thrown and disarmed gear, spent arrows, loot (Captain, 2026-10-13) |
| `mordhuo.townSpells` | True | Any spell in town (Captain, 2026-10-27: "allow summon daemon (any spell) in town"): a spell's own "not in town" and the refusal of fields, summons and area spells aimed at a town spot are lifted (`GuardedRegion.OnBeginSpellCast`, `SpellHelper.CheckTown`; server `4e987c613`). False restores UO's |
| `mordhuo.guardsEnabled` | False | Nobody is a guard candidate: no guard is ever called, sent or warned of. Murderers being refused by vendors is untouched; town spell restrictions follow `mordhuo.townSpells` |

New characters start with only the skills picked at creation; every other skill is 0. That is
stock ModernUO behaviour.

**Realtime skill gains.** UO gained combat skills inside its hit roll, which realtime combat
removed, so they're restored where UO had them, for the gain alone (the Captain: no whiffs, damage
as in UO):
- A blow that reaches a body (landed, parried, blocked, chambered or clashed) runs the weapon's UO
  hit check for the attacker's weapon skill; the roll's result is ignored. Air swings gain nothing.
- A landed blow gains Tactics and Anatomy through UO's own damage code, as before.
- A parry or block **with a shield in hand** checks Parrying, UO's shield skill.
- An arrow or bolt that hits checks Archery.
- Spells are unchanged: fizzle and Magery, Resisting Spells, Evaluating Intelligence and damage as
  in UO.

**Open design points** (pre-AOS rules, now that whiffs are gone): the weapon skill (Swordsmanship,
Macing, Fencing, Wrestling, Archery) only ever set the chance to hit, so it now does nothing but
rise; and Parrying set UO's random shield block, which realtime parries replaced. Both are
candidates for a new role.

### Aiming rulings *(Captain, 2026-10-12)*

- **Arrows and bolts take their direction at the moment they fire**, not when the button is
  pressed: a quick click fires when the draw completes, along wherever the cursor points then.
  Fixing it at the click was considered and rejected, because it locks the archer in too strictly. Mordhau
  slows the mouse while an arrow is nocked; meaningless in an isometric view, where it would break
  everything. Shots aim at a point (the cursor), never at a person: nothing re-targets or homes.
- **Instant spells (Lightning, Harm, Explosion, Curse, Paralyze...) clicked on a character always
  land**, as in classic UO; fast movement, which makes a character hard to click, is how to
  avoid them. Missile spells (Magic Arrow, Fireball, Energy Bolt) fly and can be dodged. Razor's
  Last Target answers the cursor exactly as a click on the character does: no homing, no extra
  certainty. Considered and set aside for now: instant spells targeting tiles only (the clicked
  tile lights up, whoever stands on it is hit). Rejected because a character's head or torso
  overlaps a tile it isn't standing on, so a perfect click on the head would miss.

### Updating

- **Server code** (done this way 2026-10-11): commit on the fork's `mordhuo` branch,
  `python -I tools/export.py`, commit in `dist/`, then
  `git -C dist archive --format=tar --prefix=mordhuo/ -o ../build-check/mordhuo-dist.tar HEAD` and
  upload it with `deploy/server/droplet-update.sh` to `/tmp` and start it detached as root
  (`setsid nohup bash /tmp/droplet-update.sh [obsolete.setting ...] > /root/droplet-update.log 2>&1 &`).
  It stops at once (**no autosave wait**, Captain 2026-10-23, above; `MORDHUO_WAIT_AUTOSAVE=1` waits),
  removes any obsolete settings named, updates, builds and starts. The script stops the service, replaces
  `patches/`, `sim/`, `tools/` and `config/` from the archive, and in `repos/ModernUO` runs
  `git checkout -f -B mordhuo <base>` then `git am` the new patch. Untracked state is untouched
  (`Configuration/`, `Saves/`, `Backups/`, `Archives/`, the pathfinding caches). Then build
  `release linux x64` as `mordhuo` (about 10 minutes on the one vCPU) and `systemctl start mordhuo`.
  New `mordhuo.*` settings write themselves into `modernuo.json` on start. If ModernUO is ever
  re-cloned, clone it **in full**: a `--filter=blob:none` clone breaks the build, because
  Nerdbank.GitVersioning reads history. **`[save` before stopping:** ModernUO doesn't save on
  shutdown.
- **GTUO on the droplet** (2026-10-17, at the Captain's word). GTUO (GTUO.md) is a separate assembly.
  It was kept out of `dist/` until 2026-10-22; it is now exported into `dist/GTUO/` (GTUO.md Ruling
  33), but the droplet still takes it from its own archive. `droplet-update.sh` installs it only where `/opt/mordhuo/mordhuo/GTUO`
  exists: a `/tmp/gtuo.tar` uploaded with the update (`git -C GTUO archive --format=tar --prefix=GTUO/
  -o ../build-check/gtuo.tar HEAD server config`) replaces its `server/` and `config/`. After the fork's
  build, every update builds `GTUO.csproj` and lists `GTUO.dll` in `assemblies.json` again (the
  checkout resets it). A failed GTUO build starts MORDHUO without it (`/opt/mordhuo/gtuo-build.log`).
  The voice link: the droplet user `gtuo` (no shell, password locked), whose one key
  (`deploy/gtuo_link_key`, set up by `deploy/server/gtuo-link-user.sh`) may only forward to
  `127.0.0.1:2597`. The dev machine keeps that forward up (`GTUO/llama/droplet-link.py`); nothing reaches the dev machine
  from the internet.
- **The droplet changes when the Captain says "deploy"** (§2: "deploy" and "deploy local"; Captain,
  2026-10-25, replacing the 2026-10-14 rule of holding feature changes until he had tried them). Build,
  test and commit locally and report; a "deploy" goes out at once, without waiting on an autosave or
  players, and "deploy local" stops at the local shard and clients.
- **Gotcha: a detached droplet job keeps `ssh` hanging if anything is chained before it** (2026-10-14).
  `ssh … "check && setsid nohup bash job.sh > log 2>&1 < /dev/null &"` backgrounds the whole `&&`
  list, the check's output included, so the session stays attached to it and never returns (two such
  sessions, and a local loop waiting on one, were left running for hours). Run checks as their own
  `ssh` call, and make the detached job the whole remote command, ending `& disown`.
- **Build switches** (2026-10-14), in the environment of the detached run: NuGet's advisory check
  is skipped unless `MORDHUO_NUGET_AUDIT=true` (Captain, 2026-10-14: keep skipping the
  `System.Security.Cryptography.Pkcs` advisory, §11); locally, `NuGetAudit=false` before
  `dotnet run`, or the restore fails. `MORDHUO_PROFILING=true` compiles in the event-loop profiler,
  whose phases appear in the net stats: pass it on every update (the droplet runs with it).
- **Gotcha: the update stopped the server, then `git am` failed (droplet, 2026-10-14 04:42 UTC; down
  about 15 minutes).** A build writes a serialization schema (`Projects/*/Migrations/*.json`) for each
  new class; the droplet's build had made `Server.Mordhuo.WarCarrot.v0.json` untracked, and once the
  patch tracked it too, `git am` refused to overwrite it ("already exists in working directory"),
  leaving the service stopped and a half-applied am behind. **Fix in `droplet-update.sh`:** abort any
  leftover am (with the installer's identity: `git am --abort` wants one), and after the checkout
  `git clean` only the two `Migrations` folders before applying (never a wider clean:
  `Distribution/` state is untracked too). Recovery was rerunning the fixed script. The rebuild after
  such a reset is a full one, about 5 minutes; an update that changes little builds in under a minute.
- **Gotcha: the server won't start: `io_uring_setup failed: errno 12` (droplet, 2026-10-11).**
  ModernUO's network ring is sized in the engine for 4,096 connections and needs large contiguous
  kernel memory. On the 1 GB VM that is often fragmented, so setup fails with ENOMEM however much is
  free, and systemd restarts it until it happens to fit (it once took 6 minutes, another time 8
  tries before giving up). **Fix:** the unit runs `ExecStartPre=+... drop_caches; compact_memory`
  before every start; tested, first-time starts since. Also set, and harmless: `LimitMEMLOCK=infinity`,
  and the update script builds without lingering MSBuild nodes or the compiler server (my first,
  wrong, diagnosis). `systemctl show mordhuo -p NRestarts` is the tell. The real cure is a larger
  droplet or a smaller ring (an engine change).
  **Came back 2026-11-28 and stayed: the server could not start at all** (down from a clean stop on
  11-25 until the fix). The compaction no longer helped, and the cause was found: a kernel trace
  showed `io_allocate_scq_urings` getting the first 512 KB block and failing the second, and the
  kernel's fallback (single pages, `alloc_pages_bulk`) can't serve memcg-accounted allocations, so it
  returns one page and setup gives up. Nearly all the droplet's large free blocks are tagged CMA in
  `/proc/pagetypeinfo` (`CmaFree` ~470 MB while `CmaTotal` reads 0), usable only by movable pages;
  the rest had nothing above 128 KB after 47 days up. A probe of `io_uring_setup` alone: 4096
  entries fine, 8192 ENOMEM every time, as root or not, memlock irrelevant. **Fix:** `MaxConnections`
  64 in the fork (`NetState.Network.cs`, Captain: "I don't want MordhUO getting overwhelmed and
  blocking other work that the server is used for. we have very few players anyway"), so the rings
  take a few pages; `network.maxBufferSlabs` defaults to 8 to divide it (the droplet's pinned 128
  was removed). The droplet is shared with other services: **no reboot** to cure this kind of thing
  without the Captain's word. Load tests above ~60 bots no longer fit.
- **Changed combat defaults reach the droplet by migration**, not by hand: a value in
  `combat.json` beats a new default, so `CombatConfig.Load` bumps `ProfileVersion` and moves each
  changed default only where the file still holds the old one (version 5, 2026-10-13: parry window,
  pickup reach, the two regen delays), and adds weapon mappings generated since the file was made (the
  lance). New keys write themselves in at their defaults, in `movement.json` too.
- **Server and client go together** when movement or protocol changes (the mount fix did): a new
  server with an old client, or the reverse, mispredicts and rubber-bands.
- **Client:** `deployclient/build.ps1`, test, zip `deployclient/MORDHUO/`, replace
  `website/mordhuo.zip`, upload `website/` to Cloudflare Pages. Tell players to keep `settings.json`
  and `Data\` when they update.
- **Map drift:** the droplet's map is from client 7.0.114.65. If EA patches Felucca, players'
  clients and the server would disagree and movement would rubber-band; re-upload
  `map0LegacyMUL.uop`, `statics0.mul` and `staidx0.mul` from the patched client.

---

## 11. Netcode study *(2026-10-14)*

**The question** (Captain): MORDHUO sends far more per second than classic UO. How many people can
be on one screen before lag, compared with classic UO, and what does the netcode, the client and the
droplet each allow?

**Answer, in short.** The client and players' connections are not the limit: at 200 bots on one
screen the camera client held 60 FPS with under 2 ms of work a frame (the dev machine), and a player receives
75 KB/s (0.6 Mbit/s). The limit is the server's single vCPU. On the droplet as it is, protocol 6 at
30 Hz, everyone in one spot: about **330 milling or ~225 fighting** before the server uses 70% of
its vCPU, about **175 fighting with half as many monsters**, and roughly 1.7 times fewer at 60 Hz.
Lag (late ticks) starts as it nears 100%. Players spread over the map cost far less: most of the
cost grows with the square of the crowd in one place.

**Compared with classic UO**: a classic running mobile costs each watcher ~73 B/s (a 17-byte step,
~15 compressed, five a second) and a standing one nothing. MORDHUO's protocol 5 cost ~1 KB/s a
player, moving or not (14 times classic); protocol 6 costs ~380 B/s for one moving (5 times classic)
and ~60 B/s for one standing.

### Method

- **Server counters** (`MordhuoNetStats`, engine `NetworkCounters`): traffic by packet kind as
  compressed on the wire, packets in, flushes, the MORDHUO tick split into movement, combat and
  observer batches, late ticks, process CPU, GC, and in the profiling build the event loop's own
  phases (`-p:EventLoopProfiling=true`). Once a second to `Logs/netstats-*.csv`.
- **Bots** (`tools/loadbots/`): headless clients, protocol-exact (ClassicUO's own decompressor and
  packet lengths), ramped through 10/25/50/100/150/200 with 45 s measured at each step. Scenarios:
  *mill* (walk or run to a nearby point, pause 0.5–3 s), *run* (always running, no pauses),
  *idle* (stand), *fight* (mill in war mode, swing every 1.5–3.5 s at the nearest bot or monster),
  with load-test zombies (0.5 per player) for combat.
- **Camera client**: the dev client with `MORDHUO_PERF=1`, logged in among the bots, logging frames,
  update and draw time, socket backlog.
- **Local runs** pin the server to one dev-machine core (CPU 2), bots and camera on the others.
  **Droplet runs** drive the droplet from the dev machine over the internet, up to 100 bots.
- Scripts and raw data: `build-check/loadtest/` (`run-sweep.ps1`, `run-droplet.ps1`, `*-bots.csv`,
  `*-summary.csv`); `python -I tools/loadbots/compare.py build-check/loadtest <runs...>`.

### Results

**Local, one dev-machine core, 200 bots** (late ticks: 0 unless stated):

| Protocol, rate | Crowd | Per client | Server CPU | Notes |
|---|---|---|---|---|
| 5 (before), 30 Hz | milling | 208 KB/s | 29% | 1.49 M packets/s out |
| 5 | running | 206 KB/s | 33% | 16 late ticks; camera dipped to 39 FPS |
| 5 | standing | 159 KB/s | 32% | |
| 6, 30 Hz | milling | 75 KB/s | 22% | 14 k packets/s out |
| 6, 30 Hz | running | 76 KB/s | 20% | |
| 6, 30 Hz | standing | 13 KB/s | 24% | the batch loop still checks every pair |
| 6, 30 Hz near / 15 far | milling | 63 KB/s | 20% | |
| 6, 60 Hz near / 30 far | milling | 119 KB/s | 40% | |
| 6, 60 / 30 | running | 110 KB/s | 36% | |

**Droplet, 100 bots from the dev machine** (CPU of its one vCPU; tick = wall time per tick):

| Protocol, rate | Crowd | Per client | Server CPU | Tick | Out |
|---|---|---|---|---|---|
| 5, 30 Hz | milling | 101 KB/s | 17.5% | 2.4 ms | 10 MB/s (81 Mbit/s) |
| 6, 30 Hz | milling | 34 KB/s | 14.5% | 2.3 ms | 3.3 MB/s |
| 6, 30 Hz | running | 44 KB/s | 15.3% | 2.5 ms | 4.4 MB/s |
| 6, 60 / 30 | milling | 60 KB/s | 24.6% | 2.1 ms (of 16.7) | 6.0 MB/s |

The droplet's vCPU does the same work in 1.5–1.6 times the CPU time of a dev-machine core, and 2.6–2.9
times the wall time (a shared vCPU: the host takes turns).

**Combat, local, 100 bots, protocol 6 at 30 Hz** (event-loop work, ms per second):

| Crowd | CPU | Loop work | MORDHUO tick | Network phase | Packets out/s |
|---|---|---|---|---|---|
| milling | 8.9% | 73 | 24 | — | 6.8 k |
| fighting each other | 15.0% | 138 | 29 | 101 | 44 k |
| fighting + 50 zombies | 21.2% | 214 | 45 | 150 | 58 k |
| protocol 5, + 50 zombies | 21.7% | 273 | 58 | — | 430 k; 49 late ticks, camera down to 6 FPS |

**Monster AI baseline** (for later AI work): 50 zombies engaged with 100 players added ~76 ms/s of
loop work on a dev-machine core (~1.5 ms/s each; ~2.5 on the droplet). Only ~8 ms/s of it was the AI
deciding; ~50 was the network phase sending what they did (their steps, swings and damage to 100
watchers), ~16 MORDHUO's combat and bodies. Faster-thinking AI will raise the decision share, and
every extra action costs the fan-out again. Compare with `v6-30-zombies-phases` and
`v6-30-fightnoz-phases`.

**The client**: at 200 bots, 60 FPS throughout, ~1 ms draw and almost no update work once other
players were placed once a frame instead of once an update (before: ~400 ms of update work a second
at 200). Two things found and fixed: a socket read capped at 4 KB an update (a crowd's traffic
could queue when frames slow down; now 16 KB), and the per-update placement. Long stretches at 4–5
FPS seen in some runs were Windows throttling an unwatched window, not load.

### What changed (protocol 6)

Savings 1–4 of the study's first pass, plus the Captain's 60 Hz request:

1. **Idle suppression**: a player whose position, velocity, facing and flags haven't changed isn't
   repeated, only refreshed every second (`HeartbeatMs`). The client holds them still across the
   gap and keeps them for 2.5 s without news.
2. **Distance**: near players (within 5 tiles) every tick, far ones every `FarEveryTicks`.
3. **Lean, batched snapshots**: one ObserverBatch per client per tick, 18 bytes a player (positions
   at 1/4096 tile) instead of a 51-byte packet each; ~16 bytes a player on the wire.
4. **Engine duplicates**: the classic step and turn packets (0x77, and 0x20 to the owner) are no
   longer sent between MORDHUO players (`Mobile.SuppressMovementUpdate`). *Compress once* was
   superseded by batching: one packet, so one compression, per client per tick.
5. **30 or 60 Hz** (`TicksPerSecond`, with `FarEveryTicks` 2 giving 60 near / 30 far). The movement
   feel is the same at 60 (`Mordhuo.Sim.Check --hz 60`: stops slide ~0.05 tile further). Cost: ~1.7
   times the server CPU and ~1.5 times the bandwidth of 30 Hz. Gain: snapshots and inputs every
   16.7 ms instead of 33, so the opponent is drawn ~35 ms fresher and hits, parries and releases are
   timed to 17 ms instead of 33. After a feel test on the local shard ("local server feels good"),
   **60 near / 30 far everywhere** (Captain, 2026-10-14: "60hz everywhere for now, i'll upgrade
   droplet if it becomes an issue"), the code default since.

### Next levers, by size

1. **The network phase** is now two thirds of the loop in a crowd: ~30 inputs a second from each
   client (each a receive, a parse and a handler), a flush per client per tick, and combat's packet
   fan-out. Candidates: two inputs per packet, inputs only on change, fewer per-attack packets.
2. **The batch loop** checks every pair every tick: 50 ms/s at 200 standing players for almost
   nothing sent, and on the droplet it ate most of what batching saved. A list of who changed, and a
   per-observer cache of who's in range, would make an idle crowd nearly free.
3. **The droplet**: not needed for today's numbers. When crowds of 150+ fighting are expected, or
   at 60 Hz, a dedicated-CPU droplet (no shared-vCPU waits: the 2.6–2.9× wall-time factor should
   fall toward the 1.5–1.6× CPU one) with 2 GB (the `io_uring` ENOMEM gotcha, §10) is the step.

### Gotchas found

- **The server's per-IP connection limiter has no sliding window** (`IPRateLimiter`): its count
  resets only after 10 s with no connection, and past 10 it refuses with a doubling backoff (to an
  hour). Steady pacing at any rate trips it. Each trip from an IP on the automatic login allowlist
  is absorbed until 10, then the IP is **revoked** from the allowlist and further trips go to the
  auto-denylist (15 min here; CrowdSec reporting is off). the dev machine's IP was revoked on 2026-10-14 and
  should return with the Captain's next normal login. Loopback and private addresses are exempt.
  Bots log in four at a time with 11 s between.
- **Restarting a shard without a save loses everything since the last one**, characters created by
  a test included (decay timers too: items on the ground keep their old countdown each restart).
- **NuGet advisory**: from 2026-10-14 the restore fails on `System.Security.Cryptography.Pkcs`
  10.0.0 (through MimeKit) because warnings are errors. **Ruling (Captain, 2026-10-14): keep
  skipping** (`NuGetAudit=false`; the update script's default), rather than pin a patched version.

### Crowds with mobs *(2026-11-05)*

Stage bots converging on the bank street, filmed and measured on the local shard (`stagecraft/scaling/SCALING.md`,
not exported). **Players alone:** ~100 converge in one spot before the server lags (the player sync's n^2 cost, as
above; the client held 60 FPS throughout). **Players each kiting a mob of townsfolk:** the town sets the ceiling, not
the players. At 32 such players (~1,850 townsfolk, ~640 chasing) one dev-machine core was saturated: GTUO's walkers
and their route searches, the riled townsfolk's AI, blows and path searches. GTUO now caps the town at 450 townsfolk
and the fighters at 250, shortens pursuits and rations route searches (GTUO.md 11m): the same 32 run at 27% of a core,
worst stall 92 ms (was 77%, 1.1 s). Found on the way: the monitoring panel's feed costs the server every fighter's
state every tick while anyone reads it, ~240 ms a second with 600 fighting; real play has no reader.

---

## Repositories

- ClassicUO: <https://github.com/ClassicUO/ClassicUO>
- ModernUO: <https://github.com/modernuo/ModernUO>
- ClassicUOMoshu (reference): <https://github.com/DatMoshu/ClassicUOMoshu>
