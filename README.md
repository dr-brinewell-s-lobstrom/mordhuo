# MORDHUO

Classic, pre-T2A Ultima Online with **free 360° movement**, **realtime, skill-based melee** in
the spirit of Mordhau, and **aimed archery and magery**, drawn with UO's original sprites. A mod
for ModernUO and ClassicUO, the standards in community-built open source UO server and client.

- **Movement:** pixel-precise in any direction, with momentum: you ease into a run and skid
  to a stop. Bodies are solid. WASD or the mouse, strafing and backpedalling, sprint and crouch.
- **Melee:** no more click-and-wait autoswing. You strike, stab and make overhead attacks
  yourself, and you can charge, feint, morph one attack into another, combo, parry, riposte,
  chamber, clash, hold up a shield, and throw or drop what's in your hand. There is no chance to
  miss any more: whether a blow lands is down to you (reach, range, timing, movement). Skill and
  gear still set how hard it hits, just as they always did in UO.
- **Mounted combat:** strike from either side of your horse, lower (couch) a spear, halberd or lance at
  a gallop and joust other riders, trample those on foot, hook riders out of the saddle and stop
  a charge dead with a long weapon's stab set against it.
- **Archery:** no target to click and no hit roll. You draw, hold at full draw while you aim and
  loose at the cursor; the arrow or bolt really flies, on an arc that drops with distance, and
  hits only whoever it actually reaches. Lead your moving targets, use cover, and raise a shield
  or parry when you see one coming. Aim at someone on a roof and the arrow goes for them at their
  height; stand too close under the roof's edge and it strikes the wall and falls. Monsters with
  bows shoot the same arrows at you, and step back to clear an edge you're hiding behind.
- **Magery:** cast on the move (slowed until the targeting cursor comes up), and break a cast off
  with Q, in peace or war mode, losing some reagents if you were far into it. Spells land where you click: on the character, on whoever stood on that tile at
  that moment, or on nobody (the effect still plays and the spell is spent). Magic Arrow, Fireball
  and Energy Bolt fly level from your hands and hit only whoever they reach.
- **Knockdowns:** F shoves the person in front of you to the ground (no damage, no crime); a
  punch can floor them, likelier with Wrestling; a lowered (couched) point or a trampling horse floors
  anyone. Animals and monsters go down too, the likelier the more worn down they are (a dragon once
  below 100 hit points). Down for 3 s: nothing can hurt you, others step over you.
- **New Boats:** take a boat's helm ("I have the bridge") and steer it like a horse; it fires torpedoes from the
  hold, flies ("take off", "ascend", "descend") and dives ("dive", "periscope depth", "surface"), hidden from
  everyone not aboard. Walking off a flying boat's plank is a fall. A boat rides the waves; `[NewBoats off` returns
  boats to classic UO.
- **Weapon trails:** `[WeaponTrails on` draws every swing's real blade as a filled arc over the
  world, exactly where it can hit.
- **Faithful look:** UO's own animations, timed by the server so every client sees the same
  swing.

And **GTUO**, the living town: Britain's streets filled with townsfolk going about their errands,
who talk back in character (answered live by a small local language model, if you run one), keep
their own tempers, fight, flee and gossip, and remember you. See *GTUO* below, and for the townsfolk told by
example, **[A Day in the Life of NPC Tamsin](A-DAY-IN-THE-LIFE.md)**: how one townsperson is written, born, walks,
talks, witnesses, fights, yields, gossips and dies, what each experience changes inside her, and whether code or the
language model decides each step.

MORDHUO is the codename for the combat and movement, GTUO for the town; it's one project. GTUO
builds on MORDHUO and can be left out (`-NoGtuo`); MORDHUO runs the same without it.

## Shard rules

What MORDHUO changes from classic UO, beyond the combat above:

- **Skill gain**: Every attempt at a skill, pass or fail, easy or impossible, raises it by **5.0**
  if it's locked up: 0 to GM in 20 uses. The **700 total** still holds: at the cap, skills locked
  down give way; with none locked down, nothing is gained. Your skill locks are your template
- **Stat gain**: Every skill attempt raises **each stat that skill trains by 1**, at GM too. 100 per
  stat, **225 total** (pre-T2A); your stat locks decide which give way
- **Death**: **Skills reset to 0 and stats to 10/10/10**. Everything you carry drops to your
  corpse, the gear you started with included (UO kept starting gear with the ghost)
- **New characters**: Only the skills picked at creation; every other skill starts at 0
- **Combat gains**: No hit roll, but gains where UO had them: a blow that reaches a body trains the
  weapon skill (Tactics and Anatomy when it lands), a parry or block with a shield trains Parrying,
  an arrow that hits trains Archery, and every harmful spell that lands on you trains Resisting
  Spells
- **Guards**: None. Town guards never come, whatever your notoriety
- **Stamina**: Running costs no stamina; it only stops it regenerating. At 1 stamina or less you can
  only walk, and at 0 while carrying too much you can't move. Carrying too much still costs stamina,
  as in UO
- **Mana**: Players regenerate mana **3x faster** than UO's rate; Meditation, Intelligence and armor
  scale it as usual
- **Mounts**: Twice foot speed, as in UO, easing into a gallop and turning slowly at speed (a full
  circle in 2 s standing, 5 s at a gallop). A full gallop straight into a wall (less than 10° off
  perpendicular) stops the horse dead and it rears, rider and all; at more of a slant, or any slower,
  the horse glances off and runs on along it.
  Fight from the saddle with UO's mounted animations: strikes only (a stab or overhead becomes a
  strike), parries included. A moving horse jumps higher than you do on foot; Space on a horse
  standing still makes it rear. A horse is yours while you ride it and for **15 seconds** after you
  get off (or fall off, or die); then it stands where you left it, no longer one of your followers,
  and anyone may get on it: the first to do so owns it. Wild horses still wander and need taming
- **Lance**: The one weapon from after T2A (Age of Shadows), allowed for jousting: it is only ever
  lowered (couched) at a gallop, never swung, and on foot you can only walk with it. In the arena's polearm chest
- **Carrots**: Every vendor sells a carrot to fight with (Mordhau's): a skinning knife's damage, a
  dagger's speed, and it can be lowered (couched) like a lance. Double-click it to take it in hand
- **Ground items**: Anything left on the ground decays after **20 minutes** (UO: an hour)
- **Spells on NPCs**: Area spells and fields reach every NPC, townsfolk included, innocent or not
  (harming one is a crime, as a blow is); UO kept them off innocents unless the caster was a
  murderer. Innocent players, and other people's pets and summons, are still spared. Paralysis holds
  townsfolk as it does monsters
- **Ghosts** pass through everyone
- **Spells in town**: every spell may be cast in town, Summon Daemon and fields included
- **Aiming**: Arrows and bolts fly along the cursor at the moment they leave the bow. Instant spells
  (Lightning, Harm, Explosion...) clicked on a character always land; Magic Arrow, Fireball and
  Energy Bolt fly and can be dodged. Targeting yourself always hits yourself
- **World**: Felucca only, pre-T2A: no Lost Lands, Khaldun, champion spawns or later creatures;
  spawns curated from ModernUO's own (`[GenWorldPreT2A`)
- **Practice arena**: Around the `[GenArena` chests and dummies. Striking a dummy is no crime; the
  law is otherwise as anywhere. The dummies teach like any target, and can be knocked down but not
  pushed about. A stable master behind the chests sells horses
- **Razor**: Supported as a plugin: put it in the client's `Data\Plugins\Razor\`

Running your own shard: these are settings in `modernuo.json` (`mordhuo.skillGainPerUse`,
`mordhuo.statCap`, `mordhuo.resetSkillsOnDeath`, `mordhuo.resetStatsOnDeath`,
`mordhuo.guardsEnabled`, `mordhuo.townSpells`, `mordhuo.manaRegenMultiplier`, `mordhuo.newbieStartingItems`,
`mordhuo.groundDecayMinutes`), read at startup.

It's a set of patches on top of [ModernUO](https://github.com/modernuo/ModernUO) (server) and
[ClassicUO](https://github.com/ClassicUO/ClassicUO) (client), plus a small shared movement library
and GTUO, a server assembly of its own beside ModernUO's content. This repository holds **only
those changes**. The installer fetches both projects at the commits
the patches were made against and applies them. No game data is included: you need your own
Ultima Online client.

**Status:** an early prototype, now running as a test shard (`server.mordhuo.com`; players
download a ready-to-run client from <https://mordhuo.com>). Felucca only, pre-T2A rules, with the
shard rules below.

---

## Requirements

- **Windows 10 or 11.** Both projects run elsewhere, but the installer is a PowerShell script for
  Windows; see *Manual install*.
- **[git](https://git-scm.com/)** and the **[.NET 10 SDK](https://dotnet.microsoft.com/download)**.
- **An Ultima Online Classic client**, installed and updated. MORDHUO reads its data files
  in place and never changes them. Tested with client 7.0.114.65.
- *Optional, for the monitoring panel:* **Python 3** with tkinter (included in the python.org
  installer).

## Install

```powershell
git clone https://github.com/dr-brinewell-s-lobstrom/mordhuo.git
cd mordhuo
.\install.ps1 -UODir "C:\Program Files (x86)\Electronic Arts\Ultima Online Classic"
```

If PowerShell refuses to run the script, first run
`Set-ExecutionPolicy -Scope Process -ExecutionPolicy Bypass` in the same window.

The installer:
1. checks for git, the .NET 10 SDK and your UO data, and reads the client version from
   `client.exe` (or pass `-ClientVersion 7.0.114.65`)
2. clones ModernUO and ClassicUO into `repos\`, each on a `mordhuo` branch at the tested commit
   (`patches\upstream.json`)
3. applies `patches\modernuo` and `patches\classicuo` with `git am`
4. builds the server, GTUO and the client (a few minutes the first time)
5. writes a local configuration from `config\`: server on `127.0.0.1:2593`, Felucca only,
   pre-T2A rules, the client pointed at your data and at the local server, and GTUO switched on
   (listed in `repos\ModernUO\Distribution\Data\assemblies.json`); `-NoGtuo` leaves it off

Your own ModernUO or ClassicUO setups elsewhere are left untouched. To reinstall or update,
delete `repos\` and run the installer again. Back up `repos\ModernUO\Distribution\Saves` first if
you want to keep the world.

## First start

1. **Server:** run `repos\ModernUO\Distribution\ModernUO.exe`. The first start asks you to
   create the owner (administrator) account. Leave the window open; Ctrl-C stops it. ModernUO
   saves every 5 minutes but **not** on shutdown, so type `[save` in game before stopping it.
2. **Client:** double-click `repos\ClassicUO\bin\Release\net10.0\cuo.exe`. Start it from its
   own folder, because it reads `settings.json` from the folder it's started in. Log in with the
   owner account. Any new name you log in with creates a player account.
3. **Test arena** (staff only): stand in Lord British's throne room in Britain castle, or wherever
   you like, type `[GenArena east` and target the floor. That places a row of 11 self-restocking
   chests with weapons, armor, shields and supplies. Then target a second spot for two training
   dummies, one standing still and one that swings at you; Esc skips them.

   The ground around the chests and dummies, out to 10 tiles beyond the outermost piece, becomes a
   **practice arena** at once. Striking the dummies is no crime; otherwise the law there is as
   anywhere (fighting a person is judged as it would be outside it), and no town's guards reach
   inside. The arena moves with the pieces and disappears when the last one is deleted. Set the distance with `ArenaRadiusTiles` in
   `combat.json`.

**Staff characters can't be hurt and can't hurt anyone.** ModernUO makes them *Blessed*. To fight,
type `[set Blessed false` and target yourself, or play a player account (a second `cuo.exe` with a
new name). Staff also start in Green Acres, a staff area off the main map. `[go britain` takes you
to town.

## Playing

The combat keys work in **war mode** (Tab). In peace mode, clicks do what they always did in UO.
In war mode, and whenever a target cursor is up, dragging across a character never pulls off its
health bar, so a click on the move still aims; pull health bars in peace mode.

- **Right mouse, hold**: Move toward the cursor. Far from the character you run, close to it you
  walk
- **W A S D**: Move up, left, down and right on screen. While a key is held you keep facing the
  cursor, so moving away from it backpedals (slower) and moving across it strafes
- **Shift**: Sprint when you'd otherwise walk
- **Ctrl**: Crouch (standing still)
- **Tab**: War mode on and off
- **Left click**: Strike. **Hold** to charge a heavier strike; it fires when you let go. With a bow
  or crossbow: draw, hold to aim at full draw, release to shoot at the cursor
- **Wheel up / down**: Stab / overhead
- **Right click, quick tap**: Parry toward the cursor. Blocks blows from the front and sides, not
  from right behind you. Needs a weapon or shield in hand
- **Q**: Feint: cancel the attack you're winding up, let a bow's draw down, or break off a spell
- **R**: With a heater, kite or round shield: **hold** 1.5 s to raise a held block, which stays up
  while you move until you press R again; blows bounce off it. With **empty hands**, hold R for a
  quick **fist block** that stops punches. With a buckler, R throws it; with a weapon and no shield,
  R throws the weapon, landing where the cursor is (within range: 8 tiles for light items, 4 for
  heavy ones)
- **Space**: Jump, on foot or mounted, for 12 stamina: half a second in the air on the speed you took
  off with, over anyone standing in the way (a running jump carries about 2.5 tiles). Blows, arrows
  and spells still reach you in the air. On a horse standing still, Space makes it rear
- **F**: On foot, war or peace mode: shove the person in front of you toward the cursor; they go
  down. Mounted, at a gallop, with a spear, halberd, lance or other long weapon: lower (couch) it (F
  again lifts it)
- **E**: Pick up the item under the cursor: on the ground (within 2 tiles) or in an open bag,
  chest or corpse
  Over something in your own pack that can be worn, E puts it on instead, swapping out what's in the
  slot (a two-handed weapon clears both hands).
- **G**: Drop what's in your hand
- **Enter**: Open and close the chat line, so typing doesn't move you

**The fighting rules, briefly:**
- **Phases.** Every attack has a windup, a release and a recovery, timed per weapon. Only the
  release hurts, and only where the blade has actually reached.
- **Stamina.** A missed attack costs stamina and a landed one gives some back. Stamina recovers
  1.5 s after the last thing that spent it, or the last blow you took; sprinting or holding up a
  shield holds it off. Run out and a guard can't hold, a blow that lands knocks your weapon away
  (you can't fight for a moment after), and a punch leaves you stunned and gasping.
- **Parries.** A parry is up for a third of a second, as in Mordhau (longer with a shield); one
  that catches nothing leaves you open for a moment. Attacking straight after a successful parry
  (a **riposte**) winds up much faster.
- **Turning.** While you attack, each weapon turns only so fast (Mordhau's turn caps): a halberd
  can't be spun round mid-swing like a dagger.
- **Overheads** come down in an arc: a near target is hit before a far one, and stepping in or
  out changes when it lands.
- **Morphs and combos.** Another attack input during a windup **morphs** it into that attack. One
  pressed during a release queues a **combo**.
- **Chambers and clashes.** Answering a blow with the same attack at the very start of your own
  windup **chambers** it. Two releases at the same instant **clash**.
- **Obstacles.** A swing that meets anything you couldn't walk through (a wall, a pillar, a tree)
  stops there and recoils, so wide strikes are awkward in tight spaces and stabs come into their
  own.
- **Held shields** stay up until you press R again, a punch knocks them aside, or a blow gets in
  from behind.
- **Fists.** Bare-handed, left click throws a swinging punch, wheel down an overhand and wheel up
  a straight punch.
- **Archery is aimed.** There's no target to click: an arrow flies where you point and hits only
  whoever it actually reaches, so lead moving targets. A raised shield or a parry stops it.
- **Weapons.** Each UO weapon takes the timings, reach and costs of its closest Mordhau weapon.
  NPCs attack realtime players with the same timing, so you can parry and dodge them too.

**From the saddle:**
- **Strikes at the cursor.** A rider's strike aims where the cursor is, as on foot. Let go of the
  gallop and the horse skids on about a tile and a half: turn the cursor onto someone you're passing
  and swing.
- **Lowering a weapon (couching, F).** At 70 % of full gallop or faster, with a weapon that can be lowered (couched: spear, short spear,
  war fork, pitchfork, halberd, bardiche, large battle axe, war mace, shepherd's crook, lance),
  the weapon lowers over half a second and is held ahead. Whoever comes within its reach in a
  narrow cone ahead of the horse is struck once, harder the faster you ride and the more squarely
  you meet them; a rider so struck is knocked from the saddle and drops what's in their hands, and
  someone on foot is knocked down. The horse turns far slower with it lowered (couched), and the weapon lifts
  again below 70 % or on F.
- **Parrying a lowered (couched) point** on foot costs 35 stamina and turns the point aside. Without the stamina the
  guard breaks: the hit lands, your hands are emptied and you're knocked down.
- **Jousting.** Two riders with points lowered (couched), each in the other's point: the one more squarely on target
  lands, and the other goes down.
- **Trampling.** A horse in war mode (it whinnies as you go to war) galloping into someone on foot
  checks to a walk and knocks them down and away.
- **Billhooks.** A landed stab with a war fork or shepherd's crook pulls a rider down.
- **Frontal stops.** A stab from a long weapon landing from ahead on a charging horse stops it dead; it rears.
  Strikes and overheads don't.
- **Knockdowns** put you down for 3 s: nothing can hurt you while you're down, others step over you,
  and a parry pressed while down goes up the moment you stand.

### The sea

The ocean and the harbours move: the classic water tiles rise and roll the way UO draws its hills, a
wind-driven sea of thousands of waves that build into sets and cancel out, whitecaps where they meet,
calm along the coast, and never quite the same twice. Type **`-water`** in chat to switch it off and on
(`-water status` says what it is doing). Its settings are in `mordhuo-water.json` beside `mordhuo.exe`;
`python tools\waterpanel.py --client <that folder>` shows them all as sliders, applied as you drag.

## GTUO

GTUO fills Britain with townsfolk, Felucca only for now. Nothing to set up: once the server runs
with GTUO on, walk into town.

- **The crowd.** The Director makes townsfolk just out of sight of each player, already on their
  way somewhere, walking baked routes between Britain's shops, banks, inns and gates, and sends
  them home once nobody has seen them for a while. Nobody watching, nothing runs: ghosts and
  players who haven't moved in 5 minutes don't count.
- **Talk to them.** Say something near a townsperson and they stop and answer, in character, from
  500 of Britain's people with homes, trades, families and gossip; they remember what you told
  them. Shopkeepers talk too and still trade on `vendor buy`. Ask the way and they walk you there.
- **Their lives.** Every townsperson has a temper and nerve: insult one and they may swing at you,
  attack one and they cry for help, the timid run, the bold pile in, and kill one in front of a
  crowd and you may meet a mob. **They hold grudges:** strike one, fight one, or kill before their
  eyes, and they know you on any later walk until you die; the bold come for you, the meek run.
  The dead stay dead, and newcomers take their places. **A wanted level** sizes the answer: a punch brings
  the victim and one more, a murder a mob of eight, a rampage up to twenty; it cools out of sight and clears when
  you die. A mob chases only while you're on its screen, and gives up a few seconds after losing sight of you:
  break line of sight and run. Strike a townsperson and you're gray, murder one and you're red; death clears both, and a blue who
  is attacked on sight fights alone, nobody joining against them. Incognito hides you from those who know you;
  polymorph into a monster and the town turns out against a monster. Muggers knock you down, take loose gold and
  an item or two from your pack (never what you wear, nor anything in a bag), and run;
  witnesses chase them. Half carry a weapon of their trade; what they carry is lootable. Every spell
  works on them, fields and paralysis included. What they think of you counts: a town that despises
  you joins a fight against you more readily, one that likes you stays out of it. Bystanders keep
  clear of a fight's blades and run when one comes near. Tell one "they attacked me" and their anger
  is for your attackers, not you. Those who saw you fall know you've been raised.
- **The Chronicle.** Every player carries The Britain Chronicle, and the criers by the two banks hand it out
  and cry its headlines. What happens in town is printed the moment it happens, if anyone saw it: murders,
  riots, a lord struck down, a daemon summoned, a tax set, folded into running stories. Townsfolk read it
  edition by edition, eight a day, and pass it on in their chats, so word goes round over an hour or two,
  reaches some and not others, and is told as hearsay they may doubt. A murder heard of costs the murderer a
  little in everyone's eyes; one who saw it holds it until you die. Killing someone who set on you is
  self-defence, never murder.
- **Thrones.** Hold Lord British's throne room for a minute and set a tax on all vendor trade, paid
  to your bank; Lord Blackthorn's takes a cut of every mugging. The town talks of whoever holds them,
  and each townsperson feels the tax by their trade: a merchant resents a high one, a beggar hardly notices.
  A lord's "stand down!" carries like a shout across a fight, though the riled seldom obey.

**Voices** are optional. Without them, townsfolk answer from their scripted lines. With them, a
small model answers every conversation live, in under a second on a mid-range GPU:

1. Get [llama.cpp](https://github.com/ggml-org/llama.cpp)'s `llama-server` and the model
   `GTUO/llama/voice.json` names (Qwen3.5-4B, Q4_K_M GGUF).
2. Write `GTUO/llama/voice.local.json` with their paths:
   `{ "llama_server": "D:/llama.cpp/llama-server.exe", "models_dir": "D:/models" }`.
3. Run `python -I GTUO/llama/serve.py` (the model) and `python -I GTUO/llama/broker.py` (the link
   to the server), each in its own window. The broker connects to the server's voice port,
   `127.0.0.1:2597`, and reconnects by itself. It writes what townsfolk heard and said to
   `GTUO/llama/logs/`.

The model server only listens on `127.0.0.1` and asks every request for an API key, which
`serve.py` makes on its first start and keeps in `voice.local.json` (the broker reads it there): a
web page open in your browser, or any other program, can't use your model. Start `serve.py` before
the broker the first time, or restart the broker once the key exists.

The model can't run anything: llama-server's tools and web UI are off, and every answer is checked
before a townsperson acts on it. Players never see that a model is involved, and with it off,
nothing tells them so.

**Staff commands** (GameMaster): `[Gtuo` opens a panel of every crowd, fight, temper and talk
setting with live sliders; `[GtuoDirector` reports on the crowd (`on`, `off`, `clear`);
`[GtuoTrace` shows what a townsperson did and why; `[GtuoTemper`, `[GtuoThrones`, `[GtuoStatus`,
`[GtuoTalker <persona>` (place a persona townsperson), `[GtuoReload`. Every MORDHUO and GTUO
command, and every setting in the `[Gtuo` panel, is in **[ADMINGUIDE.md](ADMINGUIDE.md)**, which
also lists the steps to set a shard up like ours. Its settings live in
`repos\ModernUO\Distribution\Configuration\GTUO\`, installed from `GTUO/config/` by its build.

## Monitoring panel

```powershell
python tools\combatpanel.py
```

A window that shows, live:
- the keys and buttons you press, and what each one did
- each fighter's stamina, phase and animation frame
- a to-scale timeline of every attack, parry, block and throw, with hits, parries and misses
  marked to the millisecond
- an overhead view with reach arcs, a lowered (couched) weapon's damage cone, and thrown items in flight
- an event log

It's the best way to learn the timings, or to tune them. It connects to the server (port 2594)
and the client (port 2595) on 127.0.0.1 only, and reconnects by itself.

## Tuning

Every value lives in two files in `repos\ModernUO\Distribution\Configuration\Mordhuo\`, created
with defaults on the first start:
- **`movement.json`:** speeds, acceleration, braking, skids, body size.
- **`combat.json`:** per-weapon timings, reach and stamina costs, parry and chamber windows,
  shields, throwing, and the stamina rules.

Edit a file, then type `[MovementReload` or `[CombatReload` in game; no restart needed. Movement
values are sent to every connected client at once. `python tools\weapontable.py <UO dir>
<path to combat.json>` prints the weapon table as Markdown.

## How it works

- **Positions.** The server tracks every MORDHUO player's exact position (1/2²⁰ of a tile) and
  still keeps the ordinary tile it lies on. Every tile crossing is an ordinary ModernUO move, so
  regions, AI, spells, line of sight and the rest keep working unchanged.
- **Shared movement code.** The same simulation (`sim/`, 30 ticks a second, integer maths) runs in
  the server and in the client. The client predicts your movement and corrects it against the
  server's, and draws other players slightly in the past for smoothness.
- **Combat** is decided entirely by the server, which tells clients what animation frames to show
  and when.
- **Protocol.** Everything travels in one packet (`0xFC`) that neither project otherwise uses.
  Clients that don't announce MORDHUO keep classic UO behaviour.
- **Footprint.** The server changes are all in ModernUO's content project; its engine is
  untouched.

## Manual install

On other systems, or to see what the installer does:

```sh
git clone https://github.com/modernuo/ModernUO.git repos/ModernUO
git -C repos/ModernUO checkout -b mordhuo <commit from patches/upstream.json>
git -C repos/ModernUO am ../../patches/modernuo/*.patch

git clone https://github.com/ClassicUO/ClassicUO.git repos/ClassicUO
git -C repos/ClassicUO checkout -b mordhuo <commit>
git -C repos/ClassicUO submodule update --init --recursive
git -C repos/ClassicUO am ../../patches/classicuo/*.patch
```

The clones must sit in `repos/` next to `sim/`, because both projects reference `../../sim`. Build
the server with `dotnet run --project Projects/BuildTool/BuildTool.csproj -- release <win|linux|osx>
<x64|arm64>` in `repos/ModernUO`, and the client with `dotnet build
src/ClassicUO.Client/ClassicUO.Client.csproj -c Release` in `repos/ClassicUO`. Then copy the
files in `config/` into place, replacing `{{UO_DIR}}` and `{{CLIENT_VERSION}}`:
- `modernuo.json` and `expansion.json` go to `repos/ModernUO/Distribution/Configuration/`.
- `settings.json` goes to `repos/ClassicUO/bin/Release/net10.0/`.

For GTUO, after the server: `dotnet build GTUO/server/GTUO.csproj -c Release` (it builds into
`repos/ModernUO/Distribution/Assemblies/` and copies `GTUO/config/` beside the server's
configuration), then add `"GTUO.dll"` after `"UOContent.dll"` in
`repos/ModernUO/Distribution/Data/assemblies.json`.

## Troubleshooting

- **Movement is refused or rubber-bands near some buildings.** Your UO folder may hold both an old
  `mapN.mul` and the current `mapNLegacyMUL.uop`. ModernUO reads the `.mul` and ClassicUO the
  `.uop`, so they disagree about the map. Move the old `map*.mul` and `mapdif*` files out (keep a
  copy).
- **The client says the UO folder is invalid.** It was started from another folder; start it
  from its own.
- **No hits land.** You're fighting as, or against, a Blessed staff character (see *First start*).

## Repository layout

- **`patches/`**: One patch for ModernUO and one for ClassicUO, and the upstream commits they apply
  to
- **`sim/`**: The shared movement library (`Mordhuo.Sim`) and its checker (`dotnet run --project
  sim/Mordhuo.Sim.Check`)
- **`GTUO/`**: The living town. `server/` (`GTUO.dll`), `config/` (settings, Britain's places and
  people, personas, thrones), `llama/` (the voice tier: model server, broker, prompts, the
  benchmark), `corpus/` (generating Britain's people), `tools/places.py` (Britain's places)
- **`config/`**: Configuration templates the installer fills in
- **`tools/`**: `combatpanel.py` (monitoring panel), `weapontable.py`, `mordhauprofiles.py`
  (rebuilds the weapon defaults from Mordhau's community weapon-stats sheet, saved as CSV),
  `animsheet.py` (sprite sheets of every pose and swing, from your own UO data)
- **`ADMINGUIDE.md`**: Every staff command and GTUO setting, and how to set a shard up like ours
- **`install.ps1`**: The installer

## Licences and credits

- **ModernUO patch** (`patches/modernuo`): GPL-3.0, as a modification of ModernUO. The repository
  as a whole is GPL-3.0 (`LICENSE`).
- **ClassicUO patch** (`patches/classicuo`): BSD-2-Clause, as a modification of ClassicUO
  (`patches/classicuo/LICENSE.md`).
- **`sim/`**: MIT (`sim/LICENSE`), so it can be built into both.
- **`GTUO/`**: GPL-3.0, as the rest of the repository (it builds on ModernUO's).
- **Credits.** ModernUO and ClassicUO are the work of their teams. The combat is modelled on
  **Mordhau** by Triternion, with timings and costs taken from Mordhau's weapon values (the
  community weapon-stats sheet and measurements in play). MORDHUO is not affiliated with or
  endorsed by Triternion or Electronic Arts.
- **Game data.** Ultima Online is a trademark of Electronic Arts. Its art and data are not
  included here and aren't covered by these licences; use your own client.
