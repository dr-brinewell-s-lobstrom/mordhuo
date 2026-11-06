# MORDHUO and GTUO admin guide

Staff commands added by MORDHUO (the realtime-combat server fork) and GTUO (the living towns built on it),
with what each does and how to call it. Commands are typed in game with the `[` prefix. Each needs at
least the access level shown; higher levels can use it too.

Arguments in `<angle brackets>` are required, `[square brackets]` optional, and `a|b` means one of.
After `install.ps1`, `Distribution/…` paths are in `repos/ModernUO/`, `Configuration/…`, `Data/…` and `Logs/…`
in `repos/ModernUO/Distribution/`; `GTUO/…` is this repository's.

Stock ModernUO commands are not listed, except a few used in MORDHUO's own procedures (at the end).

---

## A shard like ours

After `install.ps1` and the first start (README), as the owner:

1. `[GenWorldPreT2A`: the pre-T2A world, once (doors, decoration, signs, teleporters, spawners). Not the
   stock `[Decorate`, `[TelGen`, `[SignGen` or `[ImportSpawners` on the stock files: those bring every era.
2. `[GenArena east`, targeting where the practice arena goes (ours: beside the Britain inn, where new
   players start, at 1480, 1625), then a second spot for its dummies.
3. `[SmoothNpcs on`.
4. `[GtuoDirector set RageFactor 0.2` and `[GtuoDirector set DensityFactor 0.5` (half the crowd: ours runs
   on one shared vCPU).
5. For talking townsfolk, the voice model and broker (README, *GTUO*), on a machine with a GPU. The broker
   must reach the server's `127.0.0.1:2597`: on the same machine, or through an SSH forward.
6. `[save` before every stop: ModernUO doesn't save on shutdown.

Everything else is as installed: the shard rules in `modernuo.json` (`mordhuo.*`) and every other setting
below are ours at their defaults.

---

## GTUO: the living town

### `[Gtuo`: the settings panel

**GameMaster.** Opens a panel of every live GTUO setting, grouped down the left side: **Crowd, Pushing,
Chats, Escorts, Muggers, Fights, Tempers, Talk**. It opens on Tempers.

- **Numbers** have a slider. Click a notch on the bar to jump there, or use **−** / **+** for a fine step
  (about a hundredth of its range). The change applies at once and you get a message such as
  `RageFactor 1 -> 0.6`.
- **Switches** (on/off) have a checkbox.
- **Yellow** marks a setting changed from its default. Its **def** button sets it back; **All <group> to
  default** sets back the whole group.
- **Type values and ranges** swaps the sliders for boxes. Use it to type an exact value, and to set each
  slider's range (from/to) as you learn what's sensible, then press **Apply**. **Back to sliders** returns.
- Settings marked **(restart)** (only `TickMs`) take effect after a restart.

Where it's kept, over restarts:

| Group | File (in `Distribution/GTUO/`) | Defaults from |
|---|---|---|
| Crowd, Pushing, Chats, Escorts, Muggers, Fights, Tempers | `director.json` | `Configuration/GTUO/townsfolk.json` |
| Talk | `talk.json` | `Configuration/GTUO/gtuo.json` |
| Slider ranges | `ranges.json` | guessed: 0–1 for shares and chances, else 0 to 4× the default |

Delete a file to return its group to the defaults. The panel finds settings by reflection, so new ones
appear in it by themselves.

#### Every setting

All 156, tab by tab, with the default as shipped. A pair (`…Min`/`…Max`) is a range each townsperson
picks from. Shares and chances run 0 to 1. Tiles are counted the UO way (the larger of across and down).

**Crowd**

| Setting | Default | Does |
|---|---|---|
| `Enabled` | on | The Director: makes and walks townsfolk (also `[GtuoDirector on\|off`) |
| `TickMs` | 25 | How often walkers step, in ms (restart) |
| `DensityFactor` | 1 | Multiplies `PerPlayer`, `MaxWalkers` and `SpawnPerSecond`; 4 for a crowd test |
| `PerPlayer` | 100 | Townsfolk wanted around each player |
| `MaxWalkers` | 1200 | Townsfolk in all, at most |
| `TownCap` | 450 | Townsfolk out at once, at most, whatever `DensityFactor` x `MaxWalkers` allows: the town's size is the server's base load. 0: no cap |
| `PeopleMax` | 1000 | The town's size: living people kept in the pool. A newcomer with something to remember takes the place of one at home who carries less. 0: no cap |
| `SpawnPerSecond` | 10 | New townsfolk a second, at most |
| `SpawnMinTiles`, `SpawnMaxTiles` | 19, 30 | How far from a player new ones appear: just out of sight |
| `NearTiles` | 24 | "Near a player", for `PerPlayer`; within this +6 counts as seen |
| `ViewTiles` | 18 | A player's view: chats, fights and muggings only play out within it |
| `RetireUnseenSeconds` | 45 | Unseen this long, a townsperson goes home (deleted) |
| `IdleMinutes` | 5 | A player on one tile this long counts as gone, like a ghost, until they move (skills, speech and turning don't count); reconnecting doesn't reset it. 0: off |
| `StepMinMs`, `StepMaxMs` | 380, 520 | Walking pace, ms a step |
| `LingerMinSeconds`, `LingerMaxSeconds` | 6, 40 | Time spent at an errand's stop (a shop) |
| `GoHomeChance` | 0.35 | Unseen when an errand ends: chance of going home rather than on to another |
| `ErrandNearTiles` | 45 | Errands favour places about this close to a player |
| `ArriveTiles` | 2 | Blocked this close to its goal, a walker counts as there |
| `JoinBackoffMs`, `JoinBackoffMaxMs` | 1000, 8000 | A walker whose route search failed waits this long before the next, doubling each failure up to the second |
| `JoinBudgetPerSecond` | 80 | Route searches the town makes a second, at most (an escort a player asked for is never held back). 0: no budget |
| `BlockedBackoffSteps` | 3 | A blocked walker tries its step again after up to this many step-times (1: every step-time) |
| `GoldMin`, `GoldMax` | 2, 30 | Gold each carries |
| `ArmedChance` | 0.5 | Share carrying a weapon of their trade, drawn to fight |
| `ArmorChance` | 0.1 | Share wearing a piece of armour |
| `ArmsLootable` | on | Their weapons and armour drop when they die |
| `StopForPlayerTiles` | 3 | A walker stops for a standing player this close |
| `ResumeTiles` | 4 | …and walks on once they're farther |
| `StopMaxSeconds` | 12 | …or after waiting this long |
| `StopIgnoreSeconds` | 30 | …then ignores that player this long |
| `StopMovingMs` | 1000 | Nobody stops for a player who stepped this recently (passing through) |
| `StopMaxPerPlayer` | 3 | Most walkers stopped for one player at once |
| `StopRemarkChance` | 0.3 | Chance a walker says why it stopped |
| `RemarkGapMs` | 1500 | Least gap between such remarks, town-wide |
| `MaxChats` | 3 | Townsfolk chats at once: each line is a model call, so this throttles the GPU. 0 (with `FightMaxChats` 0) stops chats, for a test |
| `HushTiles` | 0 | Filming: townsfolk this close to a `HushNames` player stay quiet and ignore them. 0: off |
| `DummyClearTiles` | 2.5 | Townsfolk keep this far from a training dummy (a step into the ring is refused). 0: they don't |
| `ClearTiles` | 0 | Filming: townsfolk keep this far from a `HushNames` player. 0: off. `HushNames` (comma-separated) is set in `director.json` |
| `StatsCsv` | off | GTUO's costs every second to `Logs/gtuo-*.csv` |
| `CrowdLog` | off | The crowd tuning's record: a snapshot a second and a line per crowd decision to `Logs/gtuo-crowd-*.jsonl` (numbers and serials, never words) |

**Pushing**

| Setting | Default | Does |
|---|---|---|
| `PushOnFoot` | on | Walking into townsfolk in peace mode pushes them on, each into the next |
| `PushMounted` | on | Riders ease townsfolk a step aside |
| `PushChainOnFoot` | 64 | On foot: how many deep a push passes on (a safety cap) |
| `PushChainDepth` | 4 | Mounted: the same |
| `PushContactMs` | 0 | Contact before an on-foot push; 0: at once |
| `PushStaminaCost` | 1 | Your stamina per townsperson pushed |
| `PushGapOnFootMs` | 400 | Least gap between pushes of one townsperson, on foot (walking pace) |
| `PushGapMs` | 250 | The same, mounted |
| `PushedPauseMs` | 800 | A pushed townsperson waits this long before walking on |
| `PushRemarkChance` | 0.25 | Chance a pushed townsperson says something |

**Chats**

| Setting | Default | Does |
|---|---|---|
| `ChatChance` | 0.25 | Chance two who meet chat |
| `ChatRangeTiles` | 2 | How close counts as meeting |
| `ChatCooldownSeconds` | 90 | Before a townsperson chats again |
| `ChatMinLines`, `ChatMaxLines` | 3, 6 | Lines in a chat |
| `BusyTalkingMs` | 8000 | A player who spoke this recently isn't stopped for |

**Escorts**

| Setting | Default | Does |
|---|---|---|
| `LeadWaitTiles` | 5 | Leading you somewhere, a townsperson waits when you fall farther behind |
| `LeadMaxSeconds` | 300 | Gives up leading after this |
| `FollowMaxSeconds` | 120 | Walks along with you this long at most |
| `EscortLoseTiles` | 15 | You get farther: they've lost you and go back to their business |

**Muggers**

| Setting | Default | Does |
|---|---|---|
| `MuggersEnabled` | on | Muggers come for players in Britain |
| `MaxMuggers` | 4 | At once, at most |
| `MuggingEveryMinSeconds`, `MuggingEveryMaxSeconds` | 90, 240 | Time between muggings, per player |
| `MuggerApproachSeconds` | 120 | Can't reach the victim in this long: gives up |
| `MuggerGoldPercent` | 10 | Share of the victim's gold taken |
| `MuggerItemsMin`, `MuggerItemsMax` | 1, 2 | Items taken |
| `MuggerRunStepMs` | 220 | Fleeing pace, ms a step |
| `MuggerEscapeTiles` | 35 | Flees to a place at least this far from the victim |
| `MuggingJoin` | 0.25 | Share of witnesses who go after him (bolder ones more) |

**Fights**

| Setting | Default | Does |
|---|---|---|
| `FightsEnabled` | on | Townsfolk react to fights in the street |
| `FightScatterTiles` | 9 | Townsfolk this close react |
| `FriendlyRegard` | 15 | Regard at which a townsperson won't join a fight against a player |
| `RegardJoinFactor` | 1 | How much regard moves joining a fight against a player: the odds times 1 - regard/100 × this (despised at -60: 1.6 times). 0: regard doesn't count |
| `FightBlowSeconds` | 6 | A blow this recent keeps a fight going |
| `FightOverSeconds` | 8 | No blow this long: it's over |
| `FightMurderJoin`, `FightMurderWatch` | 0.25, 0.25 | After a townsperson is killed: share who join in, and who watch; the rest run |
| `FightAssaultJoin`, `FightAssaultWatch` | 0.15, 0.35 | The same when a player attacks a townsperson |
| `FightPvpJoin`, `FightPvpWatch` | 0.07, 0.6 | The same for other fights (players, monsters) |
| `FightBoldMean` | 0.45 | The town's average boldness: bolder townsfolk join more, meeker ones less |
| `PileOnPerAttacker` | 0.06 | Each second, extra chance to join for every townsperson already fighting the target |
| `PileOnMax` | 0.6 | Cap on that chance |
| `FightRunTiles` | 15 | Those who run go this far |
| `FightRunMaxSeconds` | 12 | …or run this long at most |
| `FightRunStepMs` | 220 | Running pace, ms a step |
| `FightWatchMinTiles` | 6 | Watchers stand at least this far off |
| `FightClearTiles` | 4 | Those watching or running keep this far from every fighter, and those who wander back keep clear again. 0: the fight's centre only |
| `FightReachTiles` | 3 | Within this of a fighter, they go at a run |
| `FightLingerMinSeconds`, `FightLingerMaxSeconds` | 5, 15 | Watchers stay this long after it's over |
| `FightTalkTiles` | 3 | Watchers this close talk it over |
| `FightMaxChats` | 2 | Chats about a fight allowed beyond `MaxChats` |
| `FightShoutChance` | 0.3 | Chance someone shouts as a fight starts |
| `FightShoutGapMs` | 2500 | Least gap between shouts in one fight |
| `FightOverRemarkChance` | 0.3 | Chance a watcher says something going back to their business |
| `FightLostSeconds` | 4 | A fighter with nobody left to fight stands down after this |
| `FightPerceptionTiles` | 14 | How far a fighting townsperson sees (kept inside the 18-tile screen) |
| `MaxFighting` | 250 | Townsfolk fighting at once, town-wide; past it, one that would join holds back. One struck by its target still defends itself. 0: no cap |
| `FightHoldMs` | 3000 | Held back by `MaxFighting`, how long before it asks again |

**Tempers**

| Setting | Default | Does |
|---|---|---|
| `TempersEnabled` | on | Townsfolk get riled and swing or flee |
| `RageFactor` | 0.1 | The one rage knob: multiplies every rage gain and the share who pile into fights. Higher is angrier |
| `RageDecayPerSecond` | 0.25 | Rage cooling off |
| `HitRage`, `HitThreat` | 4, 5 | Being struck: rage, and grudge against the striker |
| `WitnessTiles` | 8 | Seeing a townsperson struck this close… |
| `WitnessRage`, `WitnessThreat` | 2.5, 3 | …adds this rage and grudge (more for the twitchy) |
| `BrawlWitnessFactor` | 0.2 | A fight between townsfolk stirs onlookers this much of a player's attack |
| `JostleRage`, `JostleThreat` | 0.6, 0.4 | Being jostled in a crush (only the twitchy really mind) |
| `MoodAnnoyed`, `MoodAngry`, `MoodFurious`, `MoodAfraid` | 1.2, 2.5, 4, 1 | Rage added when a conversation leaves them so (the model's judgement of what you said) |
| `MoodCalm` | 2 | Rage and grudge taken off when a conversation calms them |
| `FightNerve` | 0.45 | Riled, they fight with at least this nerve, else run |
| `ForgetMinSeconds`, `ForgetMaxSeconds` | 6, 30 | A grudge outlasts losing sight of someone this long (the focused, longer) |
| `PursueTiles` | 9 | A target is seen within this (and in sight); the one a fighter is on is kept to this +6 |
| `GrudgeUnseenSeconds`, `GrudgeUnseenFocusSeconds` | 2, 4 | A grudge's target out of sight is let go after the first + the second x the holder's focus (0 to 1): 2 to 6 s |
| `TemperSeeTiles` | 12 | A blow from farther, or out of sight, can't be pinned on its striker… |
| `ConfusionTiles` | 6 | …so it's blamed on whoever this close is already fighting |
| `BrawlSkill` | 65 | A riled townsperson's Wrestling, Tactics and Anatomy, at least |
| `BrawlDamageMin`, `BrawlDamageMax` | 3, 9 | Their fists' damage |
| `YieldHits` | 0.25 | Below this share of health, a brawler yields |
| `YieldSeconds` | 30 | …and sits out this long |
| `GrudgesLast` | on | One of Britain's people struck by a player, fighting one, or seeing one kill someone holds it **for life** (apart from their 16 memories), until the player dies; seeing them again, riled at once: the bold fight, the meek run |
| `GrudgeRecognizeSeconds` | 30 | …not again sooner than this, once they've known someone |
| `HeatEnabled` | on | The wanted level: a number per player (in memory) that caps how many townsfolk may fight them |
| `HeatPunch`, `HeatAssault` | 1, 2 | A blow on a townsperson raises it to this; with a weapon, or a third blow in 10 s, the second |
| `HeatMurder`, `HeatMurderMore` | 3, 1 | A murder raises it to the first; each further murder adds the second (to 5). A gray name is at least 1, a red 3 |
| `HeatFallSeconds` | 60 | Out of every townsperson's sight this long, it falls a step; death sets it to 0 |
| `HeatCap0` | 0 | At level 0 (blue, nothing the town saw), how many may join against a player besides those with their own reason (a grudge-holder, someone they angered) |
| `HeatDeathClears`, `HeatMurderRed`, `HeatRedKills` | on, on, 5 | Death clears gray and red; a townsperson murdered makes the murderer red (at least this many kills) |
| `HeatMonsterBodies`, `HeatMonsterLevel` | slime, orc, lizardman, gargoyle, ogre, troll, ettin, daemon; 3 | Polymorphed into one of these bodies, a player is a monster in the street at this level: townsfolk who see them fight or flee by nerve. Other forms change nothing |
| `HeatCap1`…`HeatCap5` | 2, 4, 8, 12, 20 | How many may fight a player at each level (0: no cap): nobody more piles on, joins or is recruited by a stray blow. Lasting grudges aren't capped |

**Talk**

| Setting | Default | Does |
|---|---|---|
| `TalkRangeTiles` | 2 | Speak this close to a townsperson to start a conversation |
| `LeaveRangeTiles` | 4 | Walk farther and it ends |
| `SilenceEndsSeconds` | 30 | …or stay silent this long |
| `TurnCooldownMs` | 2000 | Least gap between your lines; quicker ones are let go |
| `MaxPlayerLineLength` | 200 | Longer lines are cut to this |
| `MaxHistoryTurns` | 8 | Turns of the conversation the model sees |
| `FillerAfterMs`, `SecondFillerAfterMs` | 1500, 4000 | A slow answer: a filler ("Hmm…") after this, a second after that |
| `GiveUpAfterMs` | 6000 | No answer by then: they give up waiting for the model |
| `ClauseGapMinMs`, `ClauseMsPerWord` | 900, 250 | Pause between spoken clauses: this many ms a word, at least the minimum |
| `NameHeardTiles` | 18 | A line naming someone this close is for them; other townsfolk let it go |
| `CalloutRangeTiles` | 8 | Quest townsfolk call out to players this close |
| `CalloutMinSeconds`, `CalloutMaxSeconds` | 20, 40 | Time between callouts |
| `MaxMemories` | 16 | Things a townsperson remembers about people, newest kept |
| `MaxMemoryLength` | 240 | Characters a memory may hold |
| `DangerSeconds` | 60 | After an attack, this long on edge: no callouts or canned replies, and the model is told |
| `AttackedCryGapMs` | 8000 | Least gap between one townsperson's cries for help, whoever the attacker |
| `CryCrowdMax` | 3 | Cries and shouts (attacked, fights, tempers, remarks) heard near each other at most, per `CryCrowdMs`; more are dropped, so a riot doesn't flood the screen. 0: no limit |
| `CryCrowdTiles` | 10 | How near counts for `CryCrowdMax` |
| `CryCrowdMs` | 4000 | The window for `CryCrowdMax` |
| `FleeSeconds` | 20 | A meek townsperson attacked runs this long |
| `FleeStepMs` | 300 | Running-away pace, ms a step |
| `ChatLingerMinSeconds`, `ChatLingerMaxSeconds` | 5, 20 | You cut into a chat: the other one hangs about this long |
| `FixedFollowSeconds`, `FixedFollowStepMs` | 120, 450 | A placed persona (`[GtuoTalker`) asked along: how long it walks with you, and its pace |
| `RespawnMinutes` | 10 | A killed persona townsperson (Mirabel) comes back home after this |

### `[GtuoDirector`: the crowd

**GameMaster.** The Director spawns and walks the townsfolk. With no argument it reports its status.

```
[GtuoDirector                       status: townsfolk out, walking, made and gone home, players in Britain
[GtuoDirector on                    start the crowd
[GtuoDirector off                   stop making new townsfolk (those out stay)
[GtuoDirector clear                 send every townsperson home at once
[GtuoDirector reload                reread Configuration/GTUO/townsfolk.json
[GtuoDirector stats                 the last second's costs: steps, blocked steps, A* re-routes, GTUO's time, memory
[GtuoDirector set PerPlayer 60      set one setting live (written to GTUO/director.json, as the panel does)
[GtuoDirector set RageFactor 0.5
[GtuoDirector unset                 delete GTUO/director.json: every setting back to townsfolk.json's
```

`set` takes any setting the panel shows; names aren't case-sensitive. `StatsCsv` set to `true` also writes
the costs once a second to `Logs/gtuo-*.csv`.

### `[GtuoTalker <persona>`: place a townsperson

**GameMaster.** Places a townsperson with that persona where you stand. Their home is that spot.

```
[GtuoTalker mirabel
[GtuoTalker garrick
```

Personas live in `Configuration/GTUO/personas/`, one JSON file each; the file's name without `.json` is what
you type (`mirabel.json` → `mirabel`).
A placed townsperson keeps their persona and memories over restarts (`GTUO/attachments.json`). If killed,
they come back home after `RespawnMinutes` (10), same look, persona and memories.

### `[GtuoAttach <persona>`: give an existing NPC a persona

**GameMaster.** Target an NPC; it takes the persona and talks. Kept over restarts like a placed one.

```
[GtuoAttach mirabel
```

### `[GtuoDetach`: take a persona off

**GameMaster.** Target an NPC; its persona (and memories) come off and it stops talking. **Use this before
removing a persona-holder for good:** one deleted while still attached is forgotten, but one *killed*
comes back.

### `[GtuoReload`

**GameMaster.** Rereads `Configuration/GTUO/gtuo.json` and the personas, without a restart.

### `[GtuoStatus`

**GameMaster.** Whether the voice broker (the link to the local model) is connected, and the townsfolk
that talk.

### `[GtuoTemper`: why someone did or didn't swing

**GameMaster.** Target a townsperson. Shows their **temper** (and the rage they swing at), **nerve** (fight
or run once riled), **focus** (how long grudges last), their **rage** now, what they're doing (calm,
fighting whom, fleeing), and their **grudges** (who, and how much). Also reports how many townsfolk are
riled. Shopkeepers and muggers have no temper. A second line, **Held for life**, lists their lasting grudges:
the player, the deed (struck, fought, murder: saw them kill someone) and when.

### `[GtuoTrace`: what a townsperson did and why

**GameMaster.** Target a townsperson for its last 80 notes since the restart, newest last, in a scrolling
window: what it heard and why it was the one to hear it (named, already talking, nearest), how it answered
(router, model, fallback) with the action and mood, whether the action was taken and what came of it
(leading, following, a failed lead and why), stopping for a player and walking on, fights, tempers,
muggings. **Target a player** (yourself) for every townsperson's dealings with them. The same notes, and
every model call whole, are in the broker's logs on the voice host (below).

### `[GtuoThrones`: Lord British's and Lord Blackthorn's thrones

**GameMaster.** Who holds each throne, the rate set, and what it has collected.

```
[GtuoThrones
[GtuoThrones vacate british         empty Lord British's throne (trade tax)
[GtuoThrones vacate blackthorn      empty Lord Blackthorn's throne (the cut of muggings)
```

### `[GtuoWhy`: why a name shows its colour

**GameMaster.** Target any mobile; shows its notoriety to you (blue, grey, red...) and each check that
decides it.

### `[GtuoBakeRoutes`

**Administrator.** Bakes Britain's route network (the paths townsfolk walk) from the map again. A few
seconds, during which the server pauses. Needed after map or place changes; rebuild the places first with
`python -I GTUO/tools/places.py`. The routes also rebake by themselves when the bake rules change.

---

## MORDHUO: combat, movement, netcode

### `[SmoothNpcs [on|off]`

**Administrator.** NPCs near players move the MORDHUO way to the eye and to bodies: each glides after
its tile with momentum, drawn at any angle, and players meet it where it's drawn. Their AI, routes and
combat stay classic (a test, 2026-10-19). Kept over restarts (`Configuration/Mordhuo/smooth-npcs`).
Alone, it switches.

```
[SmoothNpcs on
[SmoothNpcs off
```

### `[NewBoats [on|off]`

**GameMaster.** New Boats (`BOATS.md`): the bridge, horse-style steering, flight, diving and torpedoes, being built
slice by slice. Off, boats sail classically and burn no coal. Kept over restarts (`Configuration/Mordhuo/boats.json`,
`Enabled`); the `[Gtuo` panel's Boats page shows and sets it and every other boat value (speeds, acceleration,
braking, turn rate, the quarter-turn margin, bridge range, coal per tile). Alone, it says whether they're on. Whatever
the switch, a realtime player rides any boat without snapping to the tile's centre. Boat deeds of all six kinds and
1,000 coal are in the arena's bandages-and-potions chest; shipwrights (one stands on Britain's east pier, kept there at
startup) and the cook sell coal, and shipwrights sell torpedoes (100 gp).

In game, besides the bridge: **"help"** aboard a boat has the tillerman list every order he knows in the speaker's journal. **"fire tube 1"** to **"4"** (or **"fire tubes 1 and 2"**) fires torpedoes from the hold (bow tubes 1 and 2, stern 3 and 4; at most two in the water per boat; not from the deep or the air). **"take off"**, **"ascend"** and **"descend"** fly the boat a level at a time (six levels, 20 Z each, 3 s a level), **"dive"**, **"periscope depth"** and **"surface"** take it down and up, **"lower periscope"** and **"raise periscope"** work the periscope at periscope depth. All of it needs New Boats on, and its numbers (torpedo speed, range, damage, the fall's damage, level height and time, the submerged speed) are in `boats.json` and the `[Gtuo` panel's Boats page.

In game (not commands): **"I have the bridge"** within 2 tiles of the tillerman takes the helm: the right mouse steers
the boat like a horse, and the captain stands still. **"Release bridge"** gives it up. Every tile sailed under New
Boats burns coal from the hold, and the spoken orders (forward, left, slow back, one, stop...) sail smoothly. **"Repair"** (or **"damage control"**) with 50 wooden planks in the hold mends the hull in a
minute (shipwrights sell planks; every boat that existed got 100 once, `GrantPlanks`; no planks, and the tillerman says so); **"damage report"** has the tillerman give the hull's hits (390; crippled at 195, sunk at 0).

```
[NewBoats on
[NewBoats off
```

### `[WeaponTrails [on|off]`

**Player** (anyone). **On for everyone at each login**; `off` hides them for the rest of that session only.
Draws every swing's real blade as a filled arc, exactly where the server's hit check places it, for you and
anyone attacking in range: strikes fan across their arc at chest height (orange), stabs grow with the thrust
(cyan), overheads come down in the air (orange while they can hit, with the ground they cover beneath); a
slice that met a body flashes white. Riders show two more: a couched point's corridor (gold at chest height,
dim while too slow to strike) and the trample's reach in war mode (red on the ground). Alone, it switches.

```
[WeaponTrails on
[WeaponTrails off
[WeaponTrails                        switch
```

Needs the current client. `Configuration/Mordhuo/weapontrails-all` (a file, any content) shows them to
everyone, even those who turned them off.

### `-water [on|off|smooth N|step MS|reload|status]` (client command)

**Player**, typed in chat with ClassicUO's `-` prefix: it acts on that client only. The sea (4.43): ocean and harbour
water drawn as rolling terrain from the classic tiles, a wind sea with whitecaps, calm at the coast, every value
wandering on its own. Alone, `-water` switches it off and on; `smooth N` sets the grid (1-8 quads a tile edge),
`step MS` makes it move in steps, `status` prints what it is doing now.

Every value lives in **`mordhuo-water.json` beside the client's `mordhuo.exe`**, written with the defaults on first
run (delete it to reset) and re-read within a tenth of a second of being saved. **`python -I tools/waterpanel.py
--client <folder with mordhuo.exe>`** opens a page of sliders for all of it (`http://127.0.0.1:8770/`), with presets
and the client's live values (orange markers: what the randomizer has each knob at now). The wind direction is locked;
`Randomize` false holds every knob exactly where it's set.

```
-water
-water off
-water smooth 3
-water status
```

### `[CombatReload`

**Administrator.** Reloads `Configuration/Mordhuo/combat.json` (the realtime combat values: timings,
damage, parries, glances...) without a restart.

### `[MovementReload`

**Administrator.** Reloads `Configuration/Mordhuo/movement.json` (speeds, acceleration, the gallop's skid,
the jump: `JumpMs` 500 in the air on foot, `MountJumpMs` 560 mounted, `JumpCooldownMs` 150, `JumpStaminaCost` 12...)
and sends the new values to every client using the movement model. A mount crashes and rears only at
`MountCrashShare` (980 ‰ of the walk-to-gallop span: 9.9 of 10 tiles/s, all but full gallop) and, with
`MountCrashOnImpact` 1, only into a wall met less than `MountCrashAngleDegrees` (10) off perpendicular; at
more of a slant it glances and slides on along the wall. `MountCrashOnImpact` 0 crashes on any contact at
that speed.

### `[NetcodeReload`

**Administrator.** Rereads `Configuration/Mordhuo/netcode.json` (snapshot batching, idle suppression, near
and far rates). `TicksPerSecond` needs a restart.

### `[NetStats [on|off]`

**Administrator.** The network and tick figures for the last 10 seconds: traffic by kind, packets, tick
times, late ticks, CPU, garbage collection.

```
[NetStats                            the last 10 seconds
[NetStats on                         record once a second to Logs/netstats-*.csv
[NetStats off
```

`mordhuo.netStatsCsv` in `modernuo.json` turns the recording on from startup.

### `[GenArena <north|south|east|west>`

**Administrator.** Places the practice arena's supply chests in a row from a targeted spot (the direction
is which way the row runs), then the four training dummies at a second targeted spot (still, swinging,
parry, GM parry, 3 tiles apart the same way). Replaces any already placed. A stable master (a stock
animal trainer) appears a tile behind the middle of the chest row, away from the dummies, and follows
the chests. Ours: chests from (1480, 1613) south, dummies from (1485, 1603) south, down the middle of
the street.

Without anyone in game: put `x y direction` (e.g. `1485 1603 south`) in
`Configuration/Mordhuo/arena-dummies`; at startup the dummies are laid there, the world saved, and the
file removed.

```
[GenArena east
```

### `[GenWorldPreT2A`

**Developer.** Populates Felucca as pre-T2A: doors, decoration, signs, teleporters, moongates and spawners,
from the curated lists in `Data/Mordhuo`. Safe to run again. The server pauses for a while.

### `[PurgeTestAccounts`

**Administrator.** Deletes the load-test accounts (`db`, `lb` or `cam` and four digits, player level only)
and their characters. The same happens at startup if `Configuration/Mordhuo/purge-test-accounts` exists.

---

## Stock ModernUO commands MORDHUO's procedures use

| Command | Used for |
|---|---|
| `[save` | Save the world now. **ModernUO does not save on shutdown**: save before stopping, or lose what changed since the last autosave (they fall at :00, :20, :40) |
| `[ImportSpawners <file>` | Load spawners, e.g. `[ImportSpawners Data/Spawns/mordhuo/felucca/<file>.json` (the wildlife files) |
| `[Decorate`, `[DoorGen`, `[SignGen`, `[TelGen` | The pieces `[GenWorldPreT2A` runs together |

---

## Files and triggers (no command)

| File | What it does |
|---|---|
| `Distribution/GTUO/director.json`, `talk.json`, `ranges.json` | The `[Gtuo` panel's settings (above); edited by hand too, `director.json` is reread when it changes |
| `Distribution/GTUO/attachments.json` | Who has a persona, their memories, look and home; those killed and waiting to come back |
| `Distribution/GTUO/people.json` | Britain's people: what each remembers and holds for life, who is dead (the dead stay dead, their memories and grudges with them), and the newcomers who took the dead's places and have something to remember |
| `Distribution/GTUO/thrones.json`, `vendors.json` | Throne holders and rates; shopkeepers' memories |
| `Configuration/GTUO/townsfolk.json` | Townsfolk types: outfits, weapons, the shops they use, and the Director's defaults |
| `mordhuo-water.json` (beside a player's `mordhuo.exe`) | **The sea's settings** (`-water`, above): written with the defaults on first run, deleting it resets them; `tools/waterpanel.py` edits it live. The client sends its live values to 127.0.0.1:8771 for the panel (loopback only) |
| `Configuration/Mordhuo/weapontrails-all` | While it exists, weapon trails are on for everyone (tests) |
| `Configuration/Mordhuo/loadtest.json` | Load tests only: zombies and a parry dummy around the bots; **never leave it on a live shard** |
| `Configuration/GTUO/selftest-brawl`, `selftest-temper` | One-shot checks at startup (the file is deleted once run); results in the server log |
| `Distribution/GTUO/selftest-temper.txt`, `selftest-mob.txt`, `selftest-riot.txt` | The same checks at runtime; they need a load-test player (a bot) online |
| `Distribution/GTUO/selftest-grudge.txt` | The walker nearest a bot is struck by it, goes home, comes back as themself beside it and must know it again; then the bot's death must forgive, and a blank newcomer be forgotten going home: PASSED or FAILED in the server log |
| `Logs/gtuo-crowd-<date>.jsonl` | With `CrowdLog` on: the crowd's record for `tuning/` (snapshots and decisions, no words) |
| `Distribution/GTUO/selftest-influence.txt` | Holds a player's name (empty: the first player online), who must stand near the crowd; on the walker nearest them it checks influence (GTUO.md 8.8): a stray blow forgiven on an apology and a deliberate one not, a debt of 100 half paid by 500 gp still riling and forgiven by 500 more, a gift raising regard. PASSED or FAILED in the server log; the walker is put back as it was |
| `Distribution/GTUO/selftest-revive.txt` | Holds a name; kills that persona-holder, to watch them come back |
| `Distribution/GTUO/selftest-lead.txt` | Holds a place tag (empty: the Conservatory); the walker nearest a bot leads it there, and is asked again 5 s later: PASSED if the lead carries on |
| `GTUO/llama/logs/<shard>-<date>.log` (voice host) | **Townsfolk, read back without logging in**: one line per thing a townsperson heard, said or did and why (the `[GtuoTrace` notes), with each model answer as the model gave it. `<shard>` is the broker's `--label`: by default `local` for game port 2597, `droplet` for 2598 (a forward to a remote server). Kept 30 days |
| `GTUO/llama/logs/<shard>-<date>.jsonl` (voice host) | Every model call whole: what the model was told (scene, situation, memories, history, the line; each persona's card once a file) and its raw answer, with timings. For tuning prompts |
| `Distribution/GTUO/spread.txt` | Holds a number; splits the online load-test bots into that many groups across Britain |
| `mordhuo-death.txt` (beside a player's `mordhuo.exe`) | **What a death or resurrection cost the client's frame rate**: every frame over 50 ms from 3 s before to 4 s after the player's own death or resurrection, with its update, draw and packet time and the slowest packet. Ask a player who reports lag on dying for it. The client command `-deadworld normal` keeps the living world for the dead for that session (a test switch; `-deadworld dead` is UO's Desolation) |
| `Logs/mordhuo-unseen.txt` (beside a player's `mordhuo.exe`) | **Mobiles the server talks about that the client hasn't got**: a weapon trail or movement update for an unknown mobile within 16 tiles, with how far it was and when and why the client last let it go (the server removed it, or it passed the client's view range), or that it never had it this session. Empty or absent if nothing went missing. Ask a player who saw an invisible attacker for it |
