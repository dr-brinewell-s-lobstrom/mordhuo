# GTUO

# A Living Britain: AI-Directed Townsfolk, Live Conversation and GTA-Style Law

MORDHUO's companion plan. MORDHUO.md stays focused on movement and combat; GTUO covers the
town brought to life: crowds of townsfolk with lives of their own, conversations with them answered
live by the dev machine's local model, and crime and law enforcement in place of teleporting guards.

**Where it stands (2026-10-17):** G1 is built and running on the local shard (§11b): a townsperson who talks, with live answers from Qwen3.5-4B in 0.3–0.5 s (Gemma 4 E4B until memory showed it ignores context, §11b) (1.2 s for the first turn on a cold slot). Awaiting the Captain's in-game test. Before it: the MORDHUO knockdown mechanics GTUO needs (§11, M), and the voice-tier benchmark (§11a). Britain only to start. §1 holds the Captain's
original braindump, unedited; §2 the rulings; §3 onward the design.

---

## 1. The braindump *(Captain, 2026-10-17)*

This is a freeform braindump after a power outage I experienced in which I had some time to think.

Our Mordhuo build exceeded all of my expectations and I feel the combat mechanics are now excellent.  During testing, I saw you spawned many bots and assigned them basic tasks, like attacking dummies or each other.

One of the gaps in UO over the decades has been it's apparent emptiness.  Traditional UO servers operated by the community rely on player GMs hand-crafting experiences for their players.  This typically consists of enhanced dungeons, various quests, and customized NPC behavior.

Despite these efforts, one of the things about UO that has always bothered me was how empty the towns are.  Britain is a sprawling metropolis of vendors and iconic structures and buildings, yet there are no townsfolk.  No NPCs wandering around dishing out quests to find their lost cat to intrepid adventurers passing by looking for something to do.  UO has always been this way, concentrating player activity around banks, dungeons, and key hotspots like xroads and such.

Where are the townsfolk?  Server compute limitations from that era likely constrained this, along with the herculuean programming involved in making such townsfolk behave in immersive ways.  In some ways, I think this may have helped UO players stay focused on each other and not get spread out too much, or distracted with their own PvE or PwNPC (players hanging with npcs, doing quests and such, rather than interacting with one another.)  Having played UO for decades I can say the system works well, the game has a long and storied history of epic guild battles and all that.  But, ~30 years later, we have AI.  We can bring this world to life for real.

In 1997, Bungie developed a kind of AI Director for Dungeon Keeper which kept things fresh.  I think we can do something similar but far more powerful.  A key concept that immediately springs to mind as important to preserve compute is the basic idea of a clipping distance, beyond which things go idle or don't render at all - truly a situation of "if a tree falls in the forest, and no one is there to hear it, does it make a sound?"  In videogames - obviously not, because that would waste compute without attention on it, without someone experiencing it.  This creates a zone of experience in which we maintain a living world for all connected players, without knowing what they will do or which way they will go, but we know their maximum speed - horses move fast, but recall/gate move you instantly - but a load time could be introduced to pad this.

Creating this living world would obviously involve the introduction of bots, which only need to move and interact when a player is there to witness them - however, a player who sees an NPC moving west at 1 tile per second consistently will expect that if they briefly leave and come back, that NPC will have traversed an expected distance, so there is a period of time after an NPC activates due to player proximity, and after all players leave its vicinity, that its behavior must continue unwitnessed in case someone comes back.  Once an NPC has not been observed for a certain amount of time, they can go completely idle or possibly even vanish completely.

The AI director's job will be to track players and ensure areas with players are bustling with canonical activity that makes sense and has some consistency.  There would be various kinds of mobiles to direct - town NPCs, wandering NPCs, and monsters.  Initially I'd like to focus more on a kind of "bustling city effect" which does not require storylines, characters with deep memories, but rather just an area-specific set of behaviors and prebuilt personalities.

The AI deciding mobile behavior, tasks, and in-game actions could be a local model, something VERY fast since it doesn't need a lot of creativity, suitable for my 3070ti.  The director, observing players, would use the local AI to generate a mobile type, starting position, behavior it's "in the middle of" upon being encountered, what movements and in-game actions they might take in the course of this, and what happens when they finish.  The goal is to outline a spec for all this that we can operate on the droplet, from here, using only my mighty 3070ti 8GB to power it.  Perhaps it could pre-generate a corpus of behaviors for various areas at random, assign them however it wants, and when a particular class of behaviors begins to deplete, the local model is tasked at a refill, which could iterate one by one on existing behaviors and, I suppose, mini-stories assigned to the various bots as inspiration for the next iteration, so there's a semblance of the progression of a world that changes while you play, and while you sleep as others play, iterating on the generated content.

I don't think I'm describing this particularly well so I hope you can weave this into a cohesive outline and strategy.  Perhaps best if I give examples of gameplay:

A player joins at the Britain inn.  The town is bustling.  People are walking everywhere, seemingly busy with lives of their own.  They sometimes stop and say things to you, some ignore you.  Some engage in conversation, with one young lady asking for help to find her lost cat 'Sniffles'.  You notice Sniffles down the street, and return to her to alert her to its location, and she goes after it.  What becomes of them you know not, since you went another direction.  Everywhere you go, NPCs are already there, busy.  Leaving an area and returning quickly appears to show those same NPCs further along in their tasks, but when you leave an area and return after a longer gap (and nobody else has been there), the characters you saw before are gone, replaced by newly generated ones all following a relevant theme for that area - shopping, gossiping about UO politics, talking deals at the bank, chatting up vendor NPCs, and so on.  Maybe another type of NPC runs by, knocks you to the ground, and mugs you and maybe gets away with it, or maybe you kill him before he escapes.

Vendor dialogue can of course become a lot more rich - they're basically vending machines who say and do little right now, so we can liven them up.

The Director - all of this would need to run on the local model - would constantly be inventing scenarios involving clusters of NPCs or monsters or bandits or whatever, doing things that feel natural for the area and dynamically injecting these experiences around players' areas of experience, while dead zones go quiet until visited:  Upon gate or recall to a bank that no one has ever visited, a brief loading screen could help kickstart things, and upon arrival they see this bustling town that feels real, behaves in ways that make sense, interact with you, sometimes give quests, and so on.

Monsters and dungeons are already pretty straightforward and well-designed:  They spawn where they're programmed to, and attack you.  We can tackle making that more interesting another day, at the moment I'm seeking a bustling GTA-like town experience.

Let's plan it!  Compute constraints may need to be calculated to determine how much pre-building of content we'd need to do, but it shouldn't be a major concern:  Even supporting a large playerbase seems possible on a 3070ti and a local model by simply letting it run for a few days prebuilding a ton of content, which refills depending on which areas deplete more, and this way I think it could support a large number of players.

Initial experiments should answer a key question:  Locally, and on the droplet over solely SSH with control of python there as needed, exactly how many NPCs could be in a player's game window, moving and behaving according to their personality profile and script governing their actions when you're not interacting with them, at the same time before the system buckles?  From what I saw of your zombie testing, it seems like you can control quite a lot of characters at one time.  Pathfinding for NPCs moving from one specific place to another several screens away would involve pathfinding, which I think would need to somehow be deterministically computed once an NPC mission is decided:  i.e., an idle old fella who just likes to talk about politics, but sits by the bank and never goes anywhere:  0 pathfinding.  An NPC heading to the magic shop to buy reagents - for such an NPC, it would need to know how to traverse from its current location to the magic shop, and how to get home after the transaction.  Players talking within 2 tiles would trigger interaction.  Getting them to react to player actions might be a more difficult task for later, as this requires communicating actions to the NPCs able to witness it, generating a response quickly via the local model and getting it to react quickly, although we might be able to simplify this into things like reacting to any combat, any magic, any tamed beast following a player, seeing players talking to each other, seeing players idle who might need assistance, and prewrite all of those interactions as well so we have a deep well to pull from.

I think that about covers it, sorry for the haphazard presentation of ideas, I normally try to structure things much better, but sometimes it's fun to just braindump like this and see the often wonderous way you can crystallize something like this into an actionable plan.  You're my creative partner in this, as you'll be designing the director so please take creative liberties to optimize this in ways perhaps I didn't imagine.

*Note on precedent:* Dungeon Keeper (1997) was Bullfrog's; the "AI Director" by name is Valve's,
from Left 4 Dead (2008). The latter is the closer model: a cheap runtime pacer driving authored
content.

---

## 2. Rulings *(Captain, 2026-10-17)*

1. **Live conversation is the centrepiece.** A player can interrupt any townsperson and talk; the
   answer is generated live on the dev machine and delivered as the NPC's speech as fast as possible, with
   fillers ("Hmm...") buying time for the generation (§7).
2. **Townsfolk can be killed.** Guards stay disabled: teleporting instakill guards are not
   believable. Law becomes GTA-style instead: guards patrol, witness and react, and can be
   defeated and escaped under the right conditions. Victims call for help; bystanders react by
   their profile (meek: run; hold: observe; intervene). Guards are beefy NPCs with a sharper eye
   for crime who intervene more forcefully. Peaceful players simply enjoy the town; GTA-style
   players may kill townsfolk, with loot tuned as we go, at the risk of NPC and player
   retaliation. Dungeons stay the better reward (§8). *(Jail: dropped, Ruling 7.)*
3. **Movement: classic tile movement out of combat; smooth in combat.** NPC combat stays as it is:
   the classic AI (pick a target, war mode, close in, swing) already plays well against the
   MORDHUO combat model and keeps compute low.
4. **A live model in the loop: yes** (covered by 1).
5. **Britain only to start.**
6. **This plan lives in GTUO.md.** MORDHUO.md stays focused on the combat mechanics; this part of
   the project is more GTA than Mordhau.

**Second round** *(Captain, 2026-10-17)*:

7. **No jail.** A player who dies already becomes a ghost and has to find a resurrection; that is
   consequence enough for now.
8. **Knockdowns everywhere.** The fall used for horse knockdowns is too funny to waste. The shove
   (MORDHUO 4.5, pending) puts a player down at once, and a downed player **cannot be attacked**
   (for playability). Punches carry a chance, by Wrestling, to knock an NPC down: 20 % at 0
   Wrestling, 90 % at 100. NPC scripts use the shove too: interrupted, or told something they
   don't want to hear, the odd townsperson shoves you down and leaves (§8.5).
9. **Scripts decide; the model talks.** A fast local model making every NPC decision live isn't
   ruled out, but it needs a feasibility study (G0e); if scripts handle behaviour well, that is
   the better path. Compute is always limited, more so as players spread over the map.
10. **The 3070 Ti is GTUO's alone while the shard is live.** If that competes with the owner's other uses of the card,
    UO's compute moves elsewhere later (Amazon Bedrock or similar), but the first job is to find
    the 3070 Ti's limits for this. The owner's general-purpose models suit coding, not this: GTUO needs a small model,
    roughly 2–8B, chosen for speed and basic creativity (§7.6).
11. **Content: PG and UO-canonical.**
12. **Heat: visible, temporary, escalating, and UO in flavour.** Like GTA's stars in function (more
    guards and harder tactics as it rises), not a literal copy. Commit a crime, be witnessed, be
    pursued, hide, and shortly be forgotten if you stay out of sight (§8.3).
13. **Every NPC talks live when spoken to.** Scripts answer the common questions ("what are you
    doing?", "where are you going?") from the scene itself; only harder ones go to the model (§7.1a).
14. **A mugger takes an item or two and about 10 % of carried gold**: he's hurrying to escape
    unnoticed and has no time for more (§8.7).
15. **GTUO stays out of MORDHUO.md.** MORDHUO is the base project GTUO builds on; nothing here
    should need changes to the combat already built, so the two stay separate until evidence says
    combining them helps.

**Third round** *(Captain, 2026-10-17)*:

16. **GTUO's code stays as isolated from MORDHUO's as is reasonable.** A MORDHUO server must run
    without GTUO. GTUO runs only on MORDHUO (it uses MORDHUO's mechanics, knockdowns among them),
    so GTUO + classic UO is never supported (§3a).
17. **NPCs walk** through whatever they're doing, unless a script gives them a reason to run. A
    mugger runs once he's done the deed.
18. **The shove pushes people down**, and a downed body can be walked over: that is how a vendor's
    doorway blocked by a stubborn or idle player is cleared.
19. **Death resets the hue and cry.** Criminal status that persists and escalates across deaths
    is very UO and not very GTA. The towns are mostly lawless: blues, grays and reds live side by
    side and police each other, with grays and reds drawing more heat.
20. **The hue and cry rides on UO's own flags**: blue (innocent), gray (committed a crime
    recently, witnessed or not), red (killed 5 or more within UO's window). Three states instead
    of five levels (§8.3).
21. **A knockdown lasts 3 s.**
22. **Players fall too**, to shoves and punches alike, and take no damage while down. A swing
    released while they're down that lands just as they stand is fair game; a parry can be
    queued while down and fires the instant they're up (§8.5).
23. **The hue and cry follows the player everywhere**: it's a property of the player, causing
    reactions wherever they go. The key difference is **town against wilderness**: towns all
    behave much the same, and the wilderness, with no guards, is far more tolerant. The corpus may
    still bias particular places within that (a dockside tavern shrugs at what the bank steps
    won't).
24. **Everyone is fair game for muggers**, and they may take anything a player has on them except
    spellbooks, which are a pain to refill.

**Fourth round** *(Captain, 2026-10-17)*:

25. **A get-up grace against shove-lock: yes** (2 s, shoves only).
26. **Killing an innocent townsperson counts toward red**, when a witness sees it.
27. **Yielding costs 100 gp.** A gray who can't pay is pursued until death or evasion. GTA's
    "five stars" is simply a gray or red with a lot of guards in tow, which makes beating or
    evading them that much harder (§8.4).
28. **A guard's sight holds the gray flag indefinitely**: it ends at death, or once the player has
    stayed out of every guard's sight for an evasion countdown in the manner of GTA's (§8.3).
29. ~~**Muggers grab at random, wearables included.** It's funnier.~~ **Superseded (Captain, 2026-10-24): "adjust
    muggers to be unable to steal things that are equipped, that's getting really annoying".** Muggers take from the
    pack only (GTUO `6c72e32`, below).

**Fifth round** *(Captain, 2026-10-17)*:

30. **MORDHUO's pieces first.** The push-down shove, punch knockdowns by Wrestling, the rules while
    down, and the parry queued while down are MORDHUO features GTUO uses. They're built first, in
    MORDHUO, so GTUO work afterwards carries no combat-mechanics context (§11, M).
31. **GTUO stays apart from the owner's other tooling.** The owner's general-purpose local model tooling serves other
    interests; GTUO is off its rails. Its implementation lives in `GTUO/` inside the `mordhuo` folder, model-server
    scripts and test results in `GTUO/llama/`. Nothing in GTUO runs from that tooling's scripts, and nothing in it
    changes for GTUO.
32. **A shared model folder** (outside the `mordhuo` folder), used by that tooling or GTUO, whichever needs a model at
    the time. It is the one path outside the `mordhuo` folder that GTUO reads (an exception to MORDHUO Directive 7, for
    model files only). If GTUO is ever published, models stay out: which model to run is the server owner's choice, by
    their hardware and taste.
33. ~~**GTUO isn't published** as a repository for now.~~ **Superseded (Captain, 2026-10-22): GTUO is
    part of the MORDHUO repository.** "As far as the Github is concerned, it's all one project:
    mordhuo." GTUO stays the codename for the town, MORDHUO for the combat and movement, and GTUO
    still never becomes something MORDHUO depends on (Ruling 16). `tools/export.py` copies the GTUO
    repo's tracked files into `dist/GTUO/`, less the benchmark results and this shard's droplet link;
    `install.ps1` builds it and lists it in `assemblies.json` (`-NoGtuo` leaves it out). Models stay
    out (Ruling 32): this machine's paths live in the git-ignored `GTUO/llama/*.local.json`.
34. **The Director is deterministic; no agent runs the game.** Nothing in the running system
    depends on Claude or any other orchestrating AI. The Director, the stage, the router, the
    validator and the corpus refill are all ordinary code; the local model is a component that code
    calls when the game calls for it (§3). Claude builds the system and, during development,
    reviews sample output to tune the prompts and the validator; it is not part of the system.
35. **Quest NPCs call out, engage, and let the script lead.** A callout attracts players; the NPC
    faces whoever speaks to it; the quest's pregenerated script takes over when it can, and the live
    model handles the opening and whatever goes off script, in the persona (§7.1b).
36. **Wildlife is the Director's too, in time** *(Captain, 2026-10-17)*. The stock wilderness was
    sparse; MORDHUO triples its wildlife spawners for now (MORDHUO.md, tools: `pret2a.py`), and
    GTUO's Director is ultimately to keep the wilderness alive around players the way it does the
    towns (§6: spawned in the seed ring, retired when cold).
37. **The Chronicle is a newspaper nobody reads whole** *(Captain, 2026-10-17)*. Interactions are
    added to the Chronicle as they happen; townsfolk learn of an entry **one day/night cycle**
    after it's added. Each townsperson, handed the day's Chronicle, **pays attention to only some
    of it** and forgets the rest, as someone skimming a long paper would: the Chronicle of
    everything happening in Britannia is presumed lengthy. Entries **fall off after a few in-game
    days**, a media and attention cycle. **Significant events** can be flagged as they occur
    (how: later) and last longer. Detail in §9.3.
38. **Townsfolk talk to each other, and a player can cut in** *(Captain, 2026-10-17)*. Now and then
    two townsfolk stop and talk. A player's line interrupts: the one named, or the nearer of the
    two, turns to the player; the other hangs about a random while, listening a few lines, then
    leaves unless someone (townsperson or player) engages them, or lingers a bit longer. Little
    attention goes to that second one, but it makes the street feel alive and less mechanical.
39. **Townsfolk keep their talk for whoever they're talking with** *(Captain, 2026-10-17)*. A line
    goes to the townsperson named in it, else to the one already in conversation with the player,
    else to the nearest; the rest go on their way. Walkers stop and look at a player who comes
    near (so there's a chance to speak), but not at one plainly busy talking with someone else, nor
    at one in warmode (2026-10-19: at a practice dummy they had stood in a ring in the swing's reach;
    *"NPCs should take no interest in attacks vs dummies"*), nor at one passing through (stepped in the
    last second), and three at most for one player (2026-10-19: they crowded round him idle). Off their
    errand they say why now and then, one remark in the town per 1.5 s (*"some should talk about it out
    loud so I know why they're doing the things they're doing"*): stopping for a player, being pushed,
    an onlooker going back to business after a fight. On foot in peace mode a player pushes through a
    crowd (*"billiard ball style ... infinite chain nudging"*): the townsperson is nudged a step along the
    line between them, a step per 400 ms (walk speed), each into the next as far as the crowd goes, for 1
    stamina a push (Crowd.cs; PushOnFoot, PushGapOnFootMs, PushChainOnFoot, PushStaminaCost; a 50 ms
    contact delay first, PushContactMs, was set to 0 the same day: the Captain suspected it of the
    rubber-banding). Riders still ease them aside. `DensityFactor` (the panel's Crowd tab, 0 to 8) multiplies the crowd for a
    test (*"multiply NPC density x4 temporarily so i can really test crowds"*). The chosen crowd
    (`PerPlayer` 100, `MaxWalkers` 1200, `SpawnPerSecond` 10, `RageFactor` 0.1) is townsfolk.json's
    own since 2026-10-19: held only in director.json, the panel's reset had gone back to the
    pre-study 14, 80 and 2, and with 350 out nobody spawned. With MORDHUO's smooth NPCs a gliding
    walker takes a diagonal step at the same pace as a straight one. The Captain's rampage through
    the x4 crowd put Tempers at 64 ms a second, its confusion scan checking sight before the cheap
    tests; now last.
40. **Taking the throne** *(Captain, 2026-10-17, ROK.md: after Reign of Kings)*. A player who stays a
    minute in **Lord British's throne room** (Castle British) or **Lord Blackthorn's throne room** (his
    castle north of Britain, around (1541, 1417, 55); called Mondain's sanctum at first, a slip the Captain set
    right on 2026-10-18) takes that throne. The room's **Viceroy** asks "What tax rate would
    you like to impose, my Lord?"; the answer sets the rate, is announced server-wide, and can be
    changed any time by talking to the Viceroy. **Lord British's** throne taxes all NPC vendor trade
    (buying and selling, Captain), **Lord Blackthorn's** takes a cut of mugger revenue, each straight to the
    holder's bank. **At most 90%:** beyond it the Viceroy refuses, as it guarantees revolt (no revolt
    mechanic: players will enforce it).
41. **Logs and memories on disk** *(Captain, 2026-10-23)*. The first word was strict (*"player dialogue should
    not be logged anywhere"*, and no writes on the voice host beyond a basic log of what townsfolk say). Shown
    that the broker's logs, the trace notes and the memory files all hold players' words or what came of them,
    the Captain kept them: *"those need to stay on for dev and analysis ... i don't want to cripple our
    observability of the world by deleting logs unnecessarily that have no exploitable attack vector
    triggerable by player dialogue."* Memories are fine on disk, since the model paraphrases them in the
    townsperson's terms ("Aldric said he ate Sniffles."): 16 a person, newest kept (`MaxMemories`, 8 until
    2026-10-23), and they die with the townsperson. **Later:**
    nothing logged from the droplet, local logging kept, on one model server (*"a problem for another day"*).
    The crowd tuning's own records carry no words (`tuning/PLAN.md` §9).
43. **Escaping grudges: disguise, not payment** *(Captain, 2026-10-24; payment allowed since 2026-10-27: 1000 gp pays
    off any grudge, §8.8)*. Asked how a player escapes grudges
    other than by dying: apologising and paying, no; buying a pardon, no; **Incognito, yes**: under it, those
    who hold a grudge don't know them, and what they do so disguised isn't held against who they are. **Polymorph
    is another matter:** *"if it's a scary monster, NPCs treat it like a monster invasion. otherwise if it's a
    friendly category polymorph, they're chill about it. but they still remember grudges in that scenario"*.
44. **Innocence and the colours** *(Captain, 2026-10-24)*. A player at wanted level 0 and blue whom a grudge-holder
    attacks on sight is the wronged party (*"HE is the criminal, technically"*): nobody else joins against them.
    Striking a townsperson makes a player gray (UO's own), murdering one red; **death clears gray and red** (Ruling
    19, built now).
42. **NPCs keep MORDHUO's combat** *(Captain, 2026-10-23)*: a townsperson's swing at a player stays a
    realtime attack (MORDHUO 4.3d), for the stray hits that spread a riot; set before the crowd tuning
    (`tuning/PLAN.md` §6.0). It replaces the same day's earlier word for classic swings.

---

## 3. Architecture: three tiers

The model never runs inside the game loop. It works in two places, neither of them the droplet's
CPU:

| Tier | Runs on | When | Does |
|---|---|---|---|
| **Corpus** | The dev machine, GTUO's model server | In batches, launched by the Captain | Writes *scenes*: cast, place, script, line pools, personas, quest flavour. Validated, shipped to the droplet |
| **Director and stage** | Droplet, ModernUO content code | Every tick | Deterministic. Picks scenes, places them around players, plays them, runs crime and law. Every NPC decision is scripted (Ruling 9). No model calls |
| **Voice** | The dev machine, GTUO's model server: a small fast model, resident | Live, per conversation | Answers what the scripts can't when a player talks to a townsperson (§7.1a). Streams lines back to the droplet |

GTUO's model server is its own, not the owner's general-purpose one: its own `llama-server` instance and model, holding the
3070 Ti while the shard is live (Ruling 10), with its launcher, settings, benchmark and the voice
broker in `GTUO/llama/` (Ruling 31). Models come from the shared model folder (Ruling 32). While
it runs, the owner's other model server can't load a model; that is the accepted cost.

**Everything here is deterministic code** (Ruling 34). Each tier is a program: the Director and
stage in `GTUO.dll`, the broker and the corpus pipeline as scripts on the dev machine. The model is called by
them, for one bounded job at a time (an answer, a scene), and its output is checked by code
before anything uses it. No agent orchestrates any of it, at runtime or in the refill.

| Folder | Holds |
|---|---|
| `GTUO/server/` | `GTUO.dll`'s project: Director, stage, router, crime and law (its own git repo) |
| `GTUO/llama/` | The model server's launcher and settings, the G0b benchmark, prompts, test results, later the voice broker |
| `GTUO/corpus/` | The pipeline: generation, validator, the corpus files that ship |
| `GTUO/config/` | Server-side settings, installed into `Distribution/Configuration/GTUO/` |

### 3a. Isolation from MORDHUO

GTUO depends on MORDHUO; MORDHUO never depends on GTUO (Ruling 16).

| Piece | Where | Without GTUO |
|---|---|---|
| **Server code** | Its own assembly, `GTUO.dll`, built from its own project in `GTUO/server/` (its own git repo, like `sim/`), referencing the fork's `Server` and `UOContent` | ModernUO loads content assemblies from `Distribution/Data/assemblies.json`. GTUO is enabled by adding `GTUO.dll` after `UOContent.dll`; without that line, MORDHUO runs exactly as it does today |
| **Hooks in MORDHUO** | A few small, generic extension points GTUO calls or listens to: knock a mobile down, is it down, shove, a knockdown event, the parry queue's state. Where ModernUO already has an event (speech, death, criminal actions, sector activation), GTUO uses that and MORDHUO adds nothing | Unused. Each hook is a MORDHUO feature in its own right, documented in MORDHUO.md |
| **Client** | None. Speech, gumps, mobiles and name hues are standard UO packets the client already handles. If GTUO ever needs a client change, it goes in as a generic MORDHUO client feature | Nothing to remove |
| **World save** | GTUO keeps nothing in it that MORDHUO alone can't load. Townsfolk are transient: recreated by the Director from its own state, never left in the save (how is a G3 question: delete-before-save, or keeping them out of serialization). The chronicle, scene clocks and usage counts live in GTUO's own files | A save made with GTUO loads without it |
| **Config** | `GTUO/config/`, installed into `Distribution/Configuration/GTUO/` | Absent |
| **Model server, broker, corpus, tools** | `GTUO/llama/`, `GTUO/corpus/`; models from the shared model folder | Absent |
| **Shard rules GTUO changes** (death resets the hue and cry, §8.3) | Applied by `GTUO.dll` through ModernUO's own events | MORDHUO keeps UO's rules |

Combat mechanics GTUO relies on (the shove, knockdowns, what a downed player can and can't do,
§8.5) are built in MORDHUO, where a server without GTUO gets them too.

Each tier degrades into the one below it. With the dev machine off, conversations fall back to the scene's
keyword answers and line pools (§7.8); with the corpus empty for a category, the Director spawns
less of it. Nothing a player sees ever says "the AI is offline".

ModernUO's threading rules (`repos/ModernUO/CLAUDE.md`, rules 3 and 10) fit this exactly: the voice
call is external I/O, so it runs off the loop with `ConfigureAwait(false)`, and each finished line
is handed back with `Core.LoopContext.Post`. It costs the single vCPU almost nothing while it waits.

---

## 4. Scenes

A scene is data, not code: JSON in a fixed schema with a closed set of verbs.

| Part | Contents |
|---|---|
| **Cast** | Roles, each with an archetype, body (0x190/0x191), pre-T2A clothing and hues, and a **persona card**: name, trade, temperament, speech style, what they know, their reaction trait (§8.2) and filler set (§7.3) |
| **Anchor** | A place tag, not coordinates: `britain.bank.steps`, `britain.mage_shop.counter` (§5) |
| **Script** | A small state machine: `walk_to(place)`, `run_to(place, reason)` (Ruling 17: NPCs walk unless the script gives a reason to run: fleeing, chasing, late for something, a mugger escaping), `idle(anim, s)`, `say(pool)`, `face(x)`, `sit`, `buy_from(vendor)`, `give(role, item)`, `follow(role)`, `shove(target)` (§8.5), `wait_until(cond)`, `exit(place)` |
| **Hooks** | `on_approach(tiles)`, `on_talk` (§7), `on_keyword(words)`, `on_interrupted`, `on_unwelcome` (told something they don't want to hear), `on_crime_seen`, `on_combat_near`, `on_spell_near`, `on_pet_near`, `on_player_idle`, `on_knocked_down` |
| **Line pools** | Several variants per line, so a repeat visit doesn't hear the same words; for a quest-giver, its callouts and the quest's dialogue too (§7.1b) |
| **Outcome** | How it ends: leave by a gate, go home, hand off to a follow-up scene, write a chronicle entry (§9.3) |
| **Interruptible** | Whether talking to them pauses the script. Default yes; a man running from a fire says "Not now!" |

Quests are **templates** with model-written flavour: lost pet, deliver an item, find a person,
fetch from a shop. Sniffles is a lost-pet instance: the cast is the young woman and the cat, the
cat's hiding place is one of a few tagged spots down the street, and the rules are fixed code.

Every verb is something UO already shows with its own art: overhead speech, walking, the bow,
salute and eat animations, sitting, the fall (Directive 1).

**Behaviour is scripted, not decided live** (Ruling 9). A scene's hooks branch on persona traits
and a seeded roll, so the same scene plays differently from one run to the next without a model
call: a gruff persona hooked `on_interrupted` might answer, ignore the player, or one time in
twenty shove them down and stalk off. Whether a live model could make these decisions instead is
G0e's question.

Townsfolk carry what their scene says they carry: the reagent shopper has reagents after the shop,
plus a little coin. Loot is tuned as we go (Ruling 2).

---

## 5. Places and paths, computed offline

- **Place graph, one per town.** Britain's points of interest, tagged once: the bank inside and its
  steps, each shop counter, the inn, taverns, benches, the fountain, the docks, the park, the
  gates, alleys, guard posts and patrol loops. Seeded from data already in the project
  (`tools/pret2a.py`'s signs, the vendor spawners, ModernUO's regions) and corrected by hand with an
  overlay in `tools/combatpanel.py`.
- **Paths, precomputed.** Every pair of places gets a stored polyline of tiles, baked once per town.
  A scene asks for "walk from A to B" and gets a stored path: **no A\* at runtime** for townsfolk.
  The politics-loving old man by the bank needs none; the reagent shopper uses two.
- **Blocked paths** (a player standing in the way, a dropped crate): the walker steps around with a
  short local search, then rejoins its polyline; a path that stays blocked marks the edge dirty for
  the next bake.

Classic tile movement (Ruling 3) makes a walker's position a pure function of time:
`tile = path[floor((now − leg_start) / step_time)]`. §6 depends on this.

---

## 6. Attention: unseen NPCs are calculated, not simulated

| Ring | Extent | What runs |
|---|---|---|
| **Hot** | Inside any player's update range (18 tiles) | Full playback: steps, speech, animations, hooks, conversations |
| **Warm** | Beyond view, inside the *return horizon* | Nothing runs. The scene keeps its clock; on re-entry its state is computed from it (position on the path, script step) |
| **Seed** | A band ahead of each player's heading, sized by top speed × lead time | New scenes start **mid-script**, at a random offset, so the town is "already busy" on arrival |
| **Cold** | Past the return horizon (e.g. 5 minutes unwatched) | Retired: cast deleted, slot returned, outcome written if any |

- **Shared world.** Rings belong to sectors, not players: two players in one street see the same
  people.
- **ModernUO already has the bones.** Sectors activate when a player comes near and deactivate when
  none is left (`Map.cs` → `OnSectorActivate`/`OnSectorDeactivate`); `BaseCreature` already
  switches its AI off in a deactivated sector (`BaseCreature.cs:4186`). The rings extend that
  idea with a clock and a return horizon.
- **Recall and gate need no loading screen.** The spell's cast delay is the warning: when Recall
  begins, its rune's destination is known, and the Director fills the destination before the
  caster lands. Placing forty mobiles from data takes milliseconds.
- **A conversation or a chase pins its sector hot** for as long as it lasts.
- **Ghosts and idle players count as nobody** *(Captain, 2026-10-22)*. A player kicked for idling came
  straight back on an auto-reconnect, and the town went on spawning and talking around him. The Director
  now skips any ghost, and anyone who hasn't left their tile for `IdleMinutes` (5): no townsfolk or
  muggers are made for them, and those near them go home unseen (`RetireUnseenSeconds`) until they move.
  A login counts as a move, unless the player was on within `IdleMinutes`: an auto-reconnect after a kick
  comes back as idle as it left (a restart forgets, and gives a fresh 5 minutes; the Captain saw that
  2026-10-23 01:17, right after an update). **Movement only** *(Captain, 2026-10-22)*: a macro can use a skill (Item
  Identification), speak or turn on the spot for hours, so none of those count. ModernUO has no idle kick of its own: its only
  inactivity disconnect is for a connection that sends nothing for 30 s, which a running client never does.

---

## 7. Live conversation

### 7.1 The flow

1. A player speaks within 2 tiles of a townsperson, or says their name, or says "hail" facing them.
   ModernUO's speech event (`OnSpeech`) already delivers it.
2. The NPC **stops its script** (the scene clock pauses; §6's arithmetic shifts `leg_start`),
   turns to face the speaker, and may bow.
3. **The router** (§7.1a) tries to answer from the scene first. Only what it can't answer goes on.
4. The server sends a request to the dev machine: persona card, scene state, a few lines of chronicle (§9.3),
   the conversation so far, the player's words, and what the NPC can see (the player's name,
   whether they're armed, a pet at heel, a criminal flag, their hue and cry, §8.3).
5. The dev machine streams the answer back. The server speaks it **one clause at a time** as clauses complete,
   at a readable pace.
6. When the player walks off (beyond 4 tiles), says farewell, or falls silent for 30 s, the NPC
   resumes its script, or a new one if the conversation changed its plans (§7.4).

### 7.1a Scripted first: the router

Every NPC talks when spoken to (Ruling 13), but most of what players say has an answer the server
already holds. The router matches the player's words against a short list of intents and answers
from the scene's own state, in the persona's words, with no model call and no delay:

| Intent | Answered from | Example |
|---|---|---|
| What are you doing? | The current script step | "Waiting on the smith. He's had my plough three days." |
| Where are you going? | The next `walk_to` place | "To the mage's shop, for reagents." |
| Who are you? / name, job | The persona card | "Mirabel. I keep the bakery on the north road." |
| Where is …? | The place graph | "The bank? East, past the fountain." |
| News, rumours | The chronicle (§9.3) | "They say a thief cut a purse by the docks yesterday." |
| Greetings, farewells, thanks | The persona's line pools | "Fair day to thee." |
| Scene keywords | The scene's `on_keyword` table | "Sniffles? Have you seen her?" |

Each answer is a phrase template filled from state ("To {place.spoken}, for {errand}."), written
by the corpus tier for each persona so the same question sounds different from each mouth.
Anything that matches no intent with confidence goes to the model. Every question the router
passes on is logged, so the intent list grows from what players actually ask.

### 7.1b Quest NPCs: call out, engage, script, fall back *(Captain, 2026-10-17)*

A quest-giver works the street rather than waiting to be found, and the scene drives the talk:

1. **Callout.** With players within earshot (~8 tiles) and nobody engaged, the NPC calls out on a
   timer from its callout pool: "Sniffles! Has anyone seen a grey cat?" The pool is pregenerated
   with the persona, so the street hears it often and never the same twice.
2. **Engage.** A player who speaks within 2 tiles, or answers the callout, gets the NPC's
   attention: it stops, turns to face that player, and the conversation begins (§7.1).
3. **The script leads.** The quest's dialogue is pregenerated: what the NPC says at each step, and
   what moves it on (the router's intents and the quest's keywords: "help", "cat", "stables"). While
   the player stays on the script, every answer is from it, instant and free.
4. **The model handles the rest.** When the player goes off script (asks the cat lady about
   Lord British's taxes), the router finds no match and the line goes to the model, in that persona.
   The TALK task tells it to answer as the person would **and steer back to what they want**:
   "Taxes? I couldn't say, I'm sure. But please, have you seen my Sniffles?" The scene's script
   then picks up again from where it was.

So the model is the opener's handler and the off-script fallback, never the quest's engine: the
quest's steps, rewards and outcomes are the script's (Ruling 34), and everything the NPC needs to
improvise in character (the persona card, the callout pool, the quest's lines) is pregen output
(§9).

### 7.2 Latency budget *(estimates; G0 measures them)*

| Stage | Estimate |
|---|---|
| Player's speech to the droplet | the player's half round trip |
| Droplet → the model host over the link | ~30–60 ms |
| Prompt processing: the persona prefix is cached (llama-server `cache_prompt`), so only the new turn is processed | ~0.05–0.2 s |
| First clause, ~10–15 tokens, from a small model held entirely in VRAM (§7.6) | ~0.1–0.3 s |
| The dev machine → droplet → player | ~50–100 ms |
| **First real words** | **~0.3–0.7 s** |

Router answers (§7.1a) skip every line but the first and the last.

### 7.3 Fillers

Fillers are deterministic, server-side and instant, and they belong to the persona: the scholar's
"Hmm. Let me think on that...", the dockhand's "Eh?", the nervous maid's "Oh! Er...".

- If the first clause arrives within **350 ms**, no filler: the answer is quick enough on its own.
- Past 350 ms, the NPC says a filler and may play a gesture.
- Past **2.5 s**, a second filler ("Where was I...").
- Past **6 s**, give up: answer from the keyword tier (§7.8) or the persona's "Forgive me, my mind
  wanders."

Fillers are written by the corpus tier with each persona, so no two townsfolk hesitate alike.

### 7.4 Answers that act

The model returns a short action line ahead of the text, held to an allowlist by llama-server's
grammar, then the speech:

```
action: lead_to britain.mage_shop
Follow me, then. Mind the cart.
```

| Action | Effect |
|---|---|
| `none` | Talk only |
| `give_quest <template>` | Starts one of the scene's quest templates |
| `advance_quest <step>` | "Sniffles is down the street" → she goes after the cat |
| `lead_to <place>` / `follow` | Walks with the player |
| `accept_item` / `give_item` | Within what the NPC carries |
| `call_guards` / `flee` | §8 |
| `shove_and_leave` | The player said something this persona won't stand for: a shove (§8.5), a parting line, and off. Allowed only for personas whose card permits it |
| `end` | Says goodbye and resumes |

The server **validates every action** against the scene: a place that doesn't exist, an item the
NPC doesn't carry, a quest the scene doesn't offer is dropped and the line spoken as `none`. The
model decides what the NPC says; the server decides what the NPC can do.

### 7.5 Memory

- **Within a conversation:** the last ~8 turns, held on the droplet.
- **Within a scene:** a few flags (met this player, quest given, insulted) that later prompts see.
- **Across days:** only through the chronicle (§9.3) and, later, the regulars (§9.4). Townsfolk
  are deliberately forgetful at first: the scope is the bustling city, not deep memory.

### 7.6 The model

- **Resident while players are on**, on GTUO's own model server (§3), holding the 3070 Ti alone
  (Ruling 10). A conversation can't wait for a model swap.
- **A small model, ~2–8B, chosen by measurement (G0b).** The owner's general-purpose models are tuned for coding and too
  large for 8 GB, so they run partly from system RAM (decode there is bound
  by streaming experts from host RAM, the GPU near idle). A small instruct model held entirely in
  VRAM, with room left for the KV cache of several parallel slots, should answer several times
  faster. G0b measures it (§11a).
- **Candidates** (downloaded 2026-10-17 to the shared model folder, all unsloth GGUFs, no vision projectors):

  | Model | File size | Role in the test |
  |---|---|---|
  | Qwen3.5-4B Q6_K | 3.53 GB | The lead candidate |
  | Qwen3.5-4B Q4_K_M | 2.74 GB | The same model smaller: is the speed worth the quality? |
  | Qwen3.5-2B Q6_K | 1.57 GB | The speed floor |
  | Qwen3.5-9B Q4_K_M | 5.68 GB | The quality ceiling that fits, with less room for slots |
  | Gemma 4 E4B Q4_K_M | 4.98 GB | A second family, to check Qwen's voice against |

  Model-card facts that shape the server settings: Qwen3.5 is hybrid (in each block of four
  layers, three Gated DeltaNet and one full attention), so a slot's KV cache is small; it thinks by
  default and must have thinking turned off for live talk (`-rea off`); its non-thinking sampling
  is temperature 0.7, top-p 0.8, top-k 20, presence penalty 1.5. Gemma 4 E4B thinks only when its
  system prompt asks; it mixes sliding-window and global attention, and its file is larger than
  "4B" suggests because each layer carries its own embedding table (4.5B effective, 8B total).
- **Runtime:** llama.cpp build 11263, the `llama-server.exe` already installed on the model host,
  used read-only as an installed program (as Python is); GTUO runs none of the owner's other scripts (Ruling 31). Own
  port, **8090** (the other server's is 8080).
- **Two traps from earlier experience with this server, built into the launcher:** `-np` with `-kvu` (`-np` alone halves
  each slot's context), and `/health` answers 503 while loading, which means "wait", not "down".
- **Prompt caching on a hybrid model is not free.** A recurrent layer's state can't be cut back to
  a shared prefix the way an attention cache can; llama.cpp reuses a prefix only from a saved
  *checkpoint*, and saves one at most every `--checkpoint-min-step` tokens, **8192 by default**,
  far longer than GTUO's prompts. *Measured (§11a):* reuse works anyway. A follow-up turn reuses
  all but its ~50 new tokens, and a new persona on Qwen reuses 637 of the ~1,000 shared tokens
  (Gemma, which isn't recurrent, reuses all of them), whatever the checkpoint spacing.
- **The prompt is layered for the cache** (§7.10).
- **Concurrency:** llama-server's parallel slots serve several conversations at once; the broker
  queues beyond that, oldest conversation first. One live conversation per player; an NPC already
  talking says "I'm speaking with someone, friend."
- **Finding the card's limit.** The figure that matters is model answers per second under
  parallel load. An illustration, every number to be replaced by G0b's: at ~400 tokens/s
  aggregate and ~40 tokens an answer, ~10 answers a second; a talking player says something every
  ~10 s and the router takes about two thirds, so ~300 players could be talking at the same moment,
  far more than are ever talking at once. Past the limit, the queue grows and fillers stretch;
  past that, overflow goes to the router's fallback and, later, to a hosted endpoint (Ruling 10).
- **The corpus tier** uses the same server when nobody is talking, or a larger model while the
  shard is quiet, if G0c shows the small one writes scenes too thinly.

### 7.7 Guardrails

- **Input:** capped at UO's speech length, control characters stripped.
- **Prompt:** a cached system prompt fixes the world (pre-T2A Britannia, Felucca only; nothing of
  T2A, UO:R or later), the persona, the format and the content rating: **PG and UO-canonical**
  (Ruling 11), with in-character refusals ("I'll not speak of such things.").
- **Output, checked before it is spoken:** length, the era filter (§9.2), no out-of-character talk
  (models, prompts, the real world). A failing line is replaced from the persona's pools.
- **Rate:** a player gets one turn every ~2 s; spam is ignored with "Slow down, slow down."
- The model has **no tools**: text in, text and one validated action out.
- **The model server needs a key** *(Captain, 2026-10-22)*. It listens on 127.0.0.1 only, but that
  still lets in every program on the dev machine and every web page open in its browser: llama-server allows
  any origin by default. So it asks every request for an API key (`serve.py` makes one on first
  start, keeps it in the git-ignored `voice.local.json` and passes it in the environment, never on the
  command line; the brokers and `pregen.py` send it, `g0b.py` makes a throwaway one per run). Tested
  2026-10-22: no key, a wrong key or a cross-site request get 401; `/health` stays open for the
  launchers. Restart the brokers after a new key.
- **What players say is logged, for now** (Ruling 41): the broker's `.jsonl` and `.log` on the voice host and
  the trace notes in the shard's log hold it, for development and analysis. The aim is to log nothing from
  the droplet while keeping local logs, on one model server; not yet built.

### 7.8 When the dev machine is unavailable

The broker's connection is the signal. While it is down, `on_talk` answers from the scene's keyword
table and line pools (the UO tradition, much enriched by the corpus), fillers are skipped, and the
town carries on. When the link returns, live answers resume at the next conversation.

### 7.9 The link

the dev machine sits behind a home internet connection, so the dev machine dials out; nothing new opens on the droplet's firewall.

- A **voice broker** on the dev machine (Python, in `GTUO/llama/`) holds one connection to the droplet and
  relays requests to GTUO's llama-server and lines back.
- Transport: an SSH local forward from the dev machine to a port the server binds on the droplet's loopback
  only (2597 proposed; 2594 and 2595 are the panel feeds), with a **dedicated key** restricted in
  `authorized_keys` to that one forward (`restrict,port-forwarding,permitopen=...`, no shell),
  not the root deploy key.
- **The Captain starts and stops the broker and its model server.** They are standing
  infrastructure the Captain runs, like maincomputer; agents don't start them (no new links without authorization; and the GPU is the Captain's to spend). Its
  setup on the droplet is an approved droplet action like any other.
- Development needs no link at all: the local test shard and GTUO's model server both run on the dev machine.

**The droplet's link, as built** *(2026-10-17; Captain: "ssh (or any connections) to the dev machine originating
from internet is not possible... we have to be sure that's ironclad secure")*. The dev machine opens the link:
`llama/droplet-link.py` keeps an SSH forward from the dev machine's `127.0.0.1:2598` to the droplet's
`127.0.0.1:2597`, and a second broker (`broker.py --game-port 2598`) talks through it. **If the droplet
were taken over:** the forward carries only connections the dev machine opens, and the ssh client runs with no
config file, agent, X11, remote forward, tun device or local command, so the droplet's sshd has nothing
on the dev machine it can open. What it *can* do is send the broker anything; the broker treats that as hostile
text: lines capped at 64 KiB, only GTUO's own request shapes accepted (cleaned, within set lengths),
8 requests a second and 12 in flight, everything printed escaped, and the model request (endpoint,
grammar, length, sampling) built by the broker alone. The model server has no tools, listens on
the dev machine's loopback only, and its output goes back down the link as text. The worst left: the droplet
keeps the dev machine's GPU busy within those limits (the local shard's voice slows), or a memory-safety bug in
Python's or llama.cpp's text handling, made unlikely by the caps. On the droplet the key is the
user `gtuo`'s, which may only forward to `127.0.0.1:2597`: no shell, no other port.

### 7.10 The prompt

Every model call is built from four layers, the most stable first, so that requests share the
longest identical opening and the server reuses it (§7.6):

| Layer | Contents | Shared by |
|---|---|---|
| **1. World** | Pre-T2A Britannia, Felucca only, Lord British, gold pieces; PG and UO-canonical; nothing of T2A, UO:R or later; how townsfolk speak | Every call |
| **2. Vocabulary** | What the model may name: place tags and their spoken names, verbs, actions, persona traits, items | Every call |
| **3. Task** | **TALK**: in character, one or two sentences, the action line first (§7.4). **PREGEN**: write one scene to the schema (§4) | Every call of that task |
| **4. Moment** | The persona card, scene state, chronicle lines, the conversation so far, the player's words | That call only |

- **Anything that varies goes in layer 4**, the time of day and a player's name included: one
  changed character early in the prompt breaks reuse of everything after it.
- **The vocabulary is enforced, not only requested.** llama.cpp holds output to a JSON schema or a
  grammar. With place tags, verbs, actions and items listed there as fixed choices, the model
  cannot name a place that doesn't exist or an action the server doesn't know.
- **TALK and PREGEN use separate slots** (llama-server's `id_slot`), so a long scene job never
  evicts a live conversation's cache.
- Layers 1–3 live as text files under `GTUO/llama/prompts/`, versioned with the code.

---

## 8. Crime and law

### 8.1 Crimes

The source is ModernUO's own notoriety: whatever already makes a player criminal (striking an
innocent, murder, theft and snooping, looting an innocent's corpse) raises a **crime event** at that
place. Practice arenas stay exempt (MORDHUO 4.3i). Crimes against players and townsfolk alike
count, and so do crimes **by** townsfolk (§8.7).

The towns are **mostly lawless** (Ruling 19). Blues, grays and reds live side by side and police
each other: attacking a gray or a red is no crime, as in UO. Guards are few and sharp-eyed, but
they can't be everywhere. ModernUO's own guard system stays off (MORDHUO shard rules); GTUO's guards
are ordinary NPCs (§8.4).

### 8.2 Witnesses

Every NPC within sight range and line of sight of a crime witnesses it; a victim's **cry for help**
extends that by hearing range, no sight needed. Each persona carries a reaction trait:

| Trait | Does |
|---|---|
| **Meek** | Flees, then reports to the nearest guard or guard post once safe |
| **Hold** | Watches from a distance, remembers the culprit, reports when a guard arrives or asks |
| **Intervene** | Steps in and fights with what they have, which in a commoner is not much |

Reactions are spoken from pre-written pools, or live if a player then talks to the witness.

A crime makes its culprit gray whether anyone saw it or not (§8.3). What a witness adds is a
**report**: guards are sent to the scene and to where the culprit was last seen, instead of
reacting only if one happens to see them. Silencing every witness before one reports means no
guards come looking: dark, and deliberately GTA. The gray name still shows to any guard who
crosses the culprit's path.

### 8.3 The hue and cry

In English common law, the **hue and cry** was the loud public outcry raised against a criminal:
"hue" from the Old French *huer*, to shout or hoot (not UO's "hue", a colour), and "cry", the
outcry itself. Everyone who heard it was bound to join the chase (the Statute of Winchester,
1285). GTUO's heat takes the name and works like GTA's stars (Ruling 12). By happy accident, here
the hue and cry shows in your name's hue.

It rides on **UO's own flags** (Ruling 20), three states, a property of the player that goes
wherever they go (Ruling 23):

| State | Comes from | Ends | In town |
|---|---|---|---|
| **Blue** | Innocent | — | A citizen like any other |
| **Gray** | Any crime, witnessed or not: UO's criminal flag (ModernUO's `ExpireCriminalDelay`, 2 minutes) | **Unpursued:** UO's own 2 minutes after the last crime. **Pursued** (a guard has seen you): only at death, a paid fine, or **evasion** (below); a guard's sight holds the flag indefinitely (Ruling 28) | Guards answer reports and act on sight: "Halt, in the name of Lord British!" A warning, then a shove, then blows meant to put you down. Say "I yield" and pay **100 gp** from carried gold, and the flag clears; can't pay, and the pursuit goes on until death or evasion (Ruling 27). Vendors refuse you; the meek flee; the bold may set on you |
| **Red** | Murderer: 5 or more murders (ModernUO's `Kills >= 5`; each count decays after 40 hours of game time, `murderSystem.longTermMurderDuration`). Killing an innocent townsperson in sight of a witness counts (Ruling 26) | **Death** (Ruling 19), or the counts decaying. Evasion ends a pursuit, not the red | Guards attack on sight and fight to kill, and more come: mounted patrols, guard mages who cast Reveal on the hidden. A crier calls your name in the streets. Townsfolk with an *intervene* trait join in. No fine buys it off |

- **Death resets it** (Ruling 19): when a gray or red player dies, `GTUO.dll` clears the criminal
  flag and the murder counts, and they come back blue. Without GTUO, MORDHUO keeps UO's own rules
  (§3a). Together with the shard's skill wipe on death, a red's career ends where a GTA rampage
  does.
- **It's visible** through UO's own name hues, to everyone, with no new art or gump; plus system
  messages in the game's voice: "Thou art accused of thievery!", "The hue and cry against thee has
  faded."
- **Town against wilderness** is the main difference (Ruling 23). Towns all behave alike: guards,
  witnesses who report, vendors who refuse. The wilderness has no guards: travellers shrug at a
  gray and keep wary of a red, and no report goes anywhere. Town limits are ModernUO's existing
  town regions. Within that, the corpus may bias places (§9.1): a dockside tavern tolerates what
  the bank steps won't.
- **Evasion** (Ruling 28), GTA's countdown in UO dress. A pursuit ends once the player has stayed
  out of **every** guard's sight for the evasion countdown. Seen again before it runs out, it
  starts over. Like GTA's, it grows with the trouble you're in: here, with the number of guards in
  tow (§8.4). Proposed, to be tuned in play: 20 s with one guard, +10 s for each more, to 90 s.
  Hiding (the Hiding skill) keeps you out of sight until a guard mage's Reveal finds you. For a
  gray, evasion also clears the flag; for a red, it only ends the chase. Messages mark it: "The
  guards have lost thy trail."
- **Escaping is always possible:** break line of sight, outrun them, hide, or leave town. The
  wilderness has no guards to keep the countdown from running.

UO's own "guards" keyword is reinterpreted: shouting it calls the nearest guard within earshot,
who walks or runs there.

### 8.4 Guards

*(2026-10-23: superseded in part by the Captain's simpler guards, §11g and `tuning/PLAN.md` §6.7: a walker
type, slightly tougher than townsfolk, in UO's guard look, arriving in greater force as the wanted level rises.)*

Beefy NPCs with real stats and gear, fighting with the existing classic AI against the MORDHUO
combat model (Ruling 3), so they can be **defeated** by better play (Directive 5). They patrol the
place graph's loops as ordinary scenes, see farther than townsfolk, and recognise a gray or red name
at once. Their tactics follow the hue and cry (§8.3): against a gray, a warning, then a shove, then
blows meant to put them down and a fine; against a red, blows meant to kill, reinforcements and
magic. A dead guard is a crime of its own, and the chronicle remembers it (§9.3).

**Escalation is the size of the pursuit** (Ruling 27). There are no stars beyond gray and red;
GTA's five stars is a gray or red with a lot of guards in tow. The pursuit grows as it goes on:
each new crime in a guard's sight, each guard struck or killed, and each reporting witness calls in
more, from patrols nearby first and then from across town, up to a ceiling the Director sets by how
many guards the town keeps. More guards make beating them harder and the evasion countdown
longer (§8.3). An unpaid fine (a gray who can't find 100 gp) keeps the pursuit alive until death or
evasion.

### 8.5 Knockdowns

The fall used for horse knockdowns (Ruling 8) becomes the town's common currency. The mechanics
belong to MORDHUO (§3a): they're combat, and a MORDHUO server without GTUO gets them too.
GTUO only uses them.

- **The shove pushes people down** (Ruling 18). MORDHUO 4.5, pending, describes a push that moves
  the body a short way; it grows a push-down when it's built.
- **Down for 3 s** (Ruling 21).
- **A downed body can be walked over** (Ruling 18): bodies stop being solid while down. That is
  how a vendor's doorway blocked by a stubborn or idle player gets cleared: shove, step over.
- **Down means no damage** (Ruling 22). A swing released while the target is down that lands just
  as they stand is fair game; against it, a parry can be **queued while down** and fires the instant
  they're up.
- **Get-up grace: 2 s** (Ruling 25). Just after standing, a player can't be shoved straight back
  down, so two muggers or a pair of guards can't hold someone on the floor. It covers shoves only;
  blows land as usual.
- **Punches knock down**, players and NPCs alike (Ruling 22), with a chance set by the puncher's
  Wrestling: 20 % at 0, 90 % at 100, in a straight line between (`20 + 0.7 × Wrestling` %). Tavern
  brawls become a scene type.
- **NPCs shove too**, by script (§4) or by a live answer's `shove_and_leave` (§7.4):
  - a gruff persona interrupted once too often, or told something they won't stand for;
  - a drunk leaving the tavern;
  - a crowd fleeing a fight, shoving through whoever stands in the way;
  - the mugger (§8.7) and the guard warning a gray (§8.4).
- **A downed NPC** gets up and reacts by trait: the meek run, the bold come back swinging.

### 8.6 Consequences that last

A murder in town is written to the chronicle: the next night's scenes gossip about it, a victim who
was a regular stays dead for a while, and the Director may double Britain's watch for a day.

### 8.7 Townsfolk criminals

The town's own crime runs the same rules from the other side. The **mugger** is the first: a scene
whose cast is a cutpurse who walks with the crowd like anyone else (Ruling 17), then closes on a
player, shoves them down (§8.5), takes **an item or two and about 10 % of their carried gold**
(Ruling 14), and **runs** for an alley or a gate. He's in a hurry to escape unnoticed himself; he
has no time for more.

- **What he can take:** anything in the player's pack **except spellbooks** (Ruling 24), picked at random;
  never what they wear or hold (Ruling 29, superseded 2026-10-24). Never the bank.
- **Anyone is fair game** (Ruling 24): blue, gray or red, rich or poor.
- **The mugger is a criminal like any player would be:** the deed makes him gray, witnesses react
  by trait, meek ones shout "Thief!", and a guard who sees it gives chase.
- **Catch him, and it's yours again.** What he took is in his pack; kill him or knock him down and
  take it back. Attacking a gray is no crime.
- **Lose him, and it's gone.** If he escapes every watcher and his scene goes cold, the loot leaves
  with him, and the chronicle records it. A later scene may bring it back: a fence in the docks
  offering a familiar item for sale.
- **Never lethal.** Muggers take goods, not lives.
- **Choosing targets:** the Director picks players who are standing still, distracted (in a
  conversation, at a vendor) or carrying gold visibly, and never twice in a row for one player.

Bandits, pickpockets (the Stealing skill, NPC-side) and brawlers follow the same pattern.

---

### 8.8 Influence: what townsfolk think of a player *(first slice built 2026-10-27, GTUO `7e22efa`, server `962bd4397`; local)*

**As built** (`server/Influence.cs`): regard and its caps, debts paid in gold, apologies for accidents, the tax's
grievance and the lord's word, with the dials in the `[Gtuo` panel (`InfluenceEnabled`, `PayoffGold`,
`PartPaidRilesFrom`, `AccidentSeconds`, `TaxRegardFactor`, `LordObeyBonus`, `ObeyRageWeight`, `LordMoodFactor`) and
`TaxStake` and `Wealth` per type in `townsfolk.json`. Where it differs from the plan below: the last change of the tax is
told to everyone as a line of the situation ("Lord Test lowered the tax on all trade from 90% to 0% a few minutes
ago.") rather than written into each person's memories; a pardon paid in full also lifts regard to at least 0, and a
forgiven accident undoes that blow's -30; the rage in the obey roll counts at most 1.5 of the threshold, at weight 0.2
(0.3 and 2 made even a beloved lord all but unheard). Gold is taken when handed over (dropped on the townsperson):
MORDHUO's gift hook (`MordhuoGifts`) runs ahead of UO's "Thou art giving me gold?", which deleted it. Not yet: gold on
the ground, and regard in the crowd's other choices (piling in, stopping to talk). Tested: `selftest-influence.txt`
(PASSED: a stray forgiven, a deliberate blow not, 100 owed, 500 gp leaves 50 and still riles, 1000 forgives, a gift
raises regard, the gold in their pack); the lord's word by stage take (Bruno took the throne, set 90%, then 0%, and
ordered an enlisted townsperson to stand down: defied at 5% with regard -83, at 18% with regard -45).

**Playtests** (`tuning/playtest.py`, the `king` scenario: the stage bot Bruno seated at 90%, a stray blow on two
bystanders, a murder and a bribed witness, talk of the tax and 0%, a deliberate blow, the lord's word, an apology, a
pardon in two parts, a daemon summoned; every line a townsperson says logged with `SpeechLog`, read back as a
transcript; the Captain's own talk with a townsperson after one). What they changed (GTUO `25f07ef`, `3f53195`):
**who started a quarrel** is kept, so a player answering an attack is self-defence (UO makes the attacked turn on the
attacker at once, which read as the player attacking: grudges, debts and "attacked by" for a sentence spoken), and a
townsperson killed in a quarrel it started is no murder; **a blow counts once** (it raises two attack events) and a
fight joined counts once; **regard keeps friends out of the mob** (`FriendlyRegard` 15: a paid-off witness had come back
with it); **the ruler is named plainly** ("The one before you is Lord Bruno himself, your ruler..."), since the model
spoke of the lord to his face in the third person; **deaths and fights remembered** (a player struck down in town, seen;
one's own part in a fight against a player); **regard cleared at a player's death offline too**; **talk bounded**
(gentler mood deltas, `LordMoodFactor` 1.5, `MoodRegardLimit` 20: a hurt townsperson's mood isn't all about the
speaker). Seen and left: a murder in the market draws a riot that lasts while its culprit stands (the harness heals the
bot, so it never ends); a meek victim flees beyond earshot of an apology; the 4B model still muddles names and events now
and then; memories outlive a player's death by design, so a harness can't fully reset a townsperson. Then (GTUO `d599402`, `Sightings.cs`; Captain:
"NPCs should remember the names of the last 10 corpses they saw"; "NPCs should be able to see any ghosts that a player
can see, and react well - not a total panic every time"; "players towing dragons and daemons should expect them to be
attacked, dragons less so since they aren't summoned, but dragons instill more fear than a pet cow"): **the dead by
name**, the last `CorpsesRemembered` (10) each saw fall, kept apart from memories and told to the model; **ghosts**,
seen as a player sees them (manifest), remembered once in `GhostNoteMinutes`, remarked on now and then by who they
were to the onlooker, heard as a moan within 4 tiles, and no cause for panic; A dead ruler is still the ruler: the throne goes with the character, not their life.

**Followers** (GTUO `781d992`; Captain: "summoning a daemon in town is an inherently hostile act, but dragons are
innocent until guilty ... a scale of follower fear vs delight with triggers along the scale for running or attacking
... if we can have the LLM judge these occurrences, framed within their personality and memories, we create a more
believable world"). Each follower has a **menace**, 0 (a cow) to 1 (a dragon, a daemon), from its hit points and body.
**Who knows whose it is** (saw it summoned beside its master, saw a tamed beast at heel, saw it attack in its master's
sight, heard someone cry "That's Bruno's daemon!") holds its doings against its master; to the rest it is a monster with
no one beside it. A **summoned horror** is a hostile act: remembered, regard lost, the master's wanted level raised to 1,
fought or fled, and its kills are its master's murders (the first `beasts` playtest's daemon had killed 7 townsfolk in
70 seconds, none of it on its master). A **tamed beast** is innocent: admired, or kept clear of by fear, never attacked,
until it attacks; then it is guilty a minute, and a dangerous one's blow on a townsperson is its master's (wanted level,
grudge), its kill a murder. Below a menace of 0.15 a beast is beneath notice and its harm a **prank** (a memory, a little
regard, a swat). Reactions are deterministic; the **model judges the notable moments** (a summoning, a dragon paraded,
an attack): the nearest free townsperson who knows tells the master what they make of it, in character, and their mood
moves regard. The engine reports a pet's blows as its master's too (UO's flagging); GTUO leaves that echo to the pet's
own event. Left for the Chronicle: a known daemon summoner, or "that loony mage with the cows", known beyond those who
saw it.

*Captain, 2026-10-27, after a session as Lord Test (§11i): "Lords get an influence bonus whereby there's an
increased chance that conversation can trigger adjustments in that NPC's perception of you, within reason. Kern was
justified but Neva should perhaps have been convincable that the newly lowered tax rate, which was the source of some
of her rage, has been quelled somewhat ... Lord's commands should have some effect, even if inadequate ... stepwise
adjustment to rage and/or attitude toward you is affectable by lowering taxes, bestowing gifts (NPCs ignore dropped gold
- they should grab for it and appreciate whomever dropped it ... a series of variables within the NPC and a pile of
memories that informs their decisions and must be adjusted, deterministically when able, LLM powered when needed".*

**One number per townsperson per player: regard**, -100 (would see them hanged) to +100 (would take a blow for them),
0 a stranger. Kept with the person in `people.json` beside their memories and lasting grudges, so it survives walks home
and restarts and dies with them. Everything below moves it by fixed rules, in code; the model is only *told* it, as a
line in the situation ("You think well of Test: he gave you gold yesterday." / "You despise Test."), and its existing
`mood:` line nudges it. **No model call is added anywhere**: GPU cost stays where it is.

| What happens | Regard | Notes |
|---|---|---|
| Struck by them | -30 | Today's lasting grudge "struck by" becomes this plus the grudge |
| Saw them kill someone | -50 | A murder, witnessed |
| Fought them, or was fought by them | -15 | |
| Given gold (dropped near them and picked up, or handed over) | + its worth to *that* person: a beggar's 10 gp is a noble's 200 | The first to reach a pile gets it |
| A spell of help cast on them (Bless, a heal) | +10 | Today's "kindness noticed" (§11g) |
| The model's mood after a line from them | calm +2, annoyed -2, angry -5, furious -8 | x2 for the throne-holder (the lord's influence bonus) |
| The throne-holder's tax | each person's grievance, below | Recomputed when the rate changes |
| A command from the throne-holder obeyed | 0, and rage falls | See "the lord's word" |

**Ceilings, "within reason".** A lasting grudge (a deed: struck, fought, a murder seen) caps regard: struck at -10,
fought at -20, a murder seen at -40, for as long as the grudge lasts (for life today, until the player's death). Kind
words move regard *under* that cap but never past it: **Kern stays angry; Neva can be calmed but not won over while
she remembers being struck.** Gold can lift the cap, below.

**Paying off a grudge** *(Captain, 2026-10-27, revising Ruling 43: "even being a known murderer can be paid off, but it
should be unlikely that a player would be carrying enough gold to do it for more than one or two NPCs at most. 1000gp to
forgive all crimes seems like a reasonable target. 500gp would get you halfway there, and possibly not enough to stop
them from attacking you if you're a known killer with multiple kills they know about")*. Each townsperson's lasting
grudges against a player add up to a **debt**: struck 20, fought 15, each murder they saw 40, at most 100. Gold given to
that townsperson pays it at 10 gp a point, so **1000 gp pays any debt**. Paid in full, every grudge it holds against the
player is forgiven (dropped from `people.json`, and a memory kept: "Test paid me 1000 gold for what he did."), and the
cap goes with them. Partly paid, the rest stands, and **30 or more still riles them on sight**: 500 gp clears a blow
(20), but a witness to two murders (80) is left at 30 and still comes after you. Gold given beyond the debt is a gift
like any other. Gold weighs on a player (UO's 0.02 stone a coin, 20 stones for 1000), so a pardon or two is what one
can carry.

**Tax grievance.** Every townsperson has a stake in the tax by type (merchants, bakers' hands and smiths high; beggars,
sailors and minstrels low; the off-duty watch a little), a number from 0 to 1 in `townsfolk.json`. Their regard toward
the throne-holder carries `-stake x rate x 0.6` (90% tax: a merchant -54, a beggar -10), recomputed whenever the rate
changes, at once and for everyone (the Viceroy's proclamation is heard across the realm). A change is also a dated
memory for each of them: "Lord Test raised the tax to 90%." / "Lord Test lowered the tax to 0%." So Neva, furious at
90%, finds her grievance gone at 0% and is told so; whether she believes it is the model's, in character.

**The lord's word.** The router gains an intent for commands from the throne-holder (stop, stand down, leave, go home,
lay down your arms: a short keyword list, no model). A riled or fighting townsperson obeys with a chance from regard,
rage and nerve, `obey = clamp(0.5 + regard/200 - 0.3 x rage/threshold + 0.2, 0.05, 0.95)`, the last 0.2 the lord's
bonus. Obeyed: rage halves and it stands down with a scripted line ("As you command, my lord."); refused: rage +1, a
scripted defiance ("Your commands mean nothing to me!"), and the model only if the player keeps talking. Each try is a
roll, nothing more: a lord who murdered half the street gets little, a well-regarded one is heeded.

**Gold on the ground.** A dropped pile within `GiftTiles` (6) of townsfolk who see it: the nearest two walk to it, the
first there takes it (into its pack: theirs now, and lootable like their arms), thanks whoever dropped it if still in
sight (a pool line), and its regard rises by the gold's worth to it. Muggers and the riled take it with no thanks.
Others who saw remember "Test was throwing gold about."

**What decides with regard.** The crowd code reads it where it already makes the same choices: piling in on a player
(Fights.cs's shares scaled down for high regard, up for low), recognition on sight (People.cs: regard below -20 riles,
as a grudge does), stopping to talk (a walker below -40 won't), and the wanted level's joiners.

**Cost.** Per townsperson per player met: one small number, kept only when not 0 (most people never meet most
players). Updates are events, not ticks; the tax recompute is one pass over the pool (about 1,000 people) on a rate
change.

**First slice to build, if approved:** regard and its ceilings, the tax grievance and its memory, the throne-holder's
commands with the obey roll, and the situation line. Gold on the ground second. Tuned with stage tests as the crowd
was (`tuning/`): a lord at 90% then 0%, a lord who murdered, a stranger giving gold.

**Apologies forgive accidents** *(Captain, 2026-10-27: "apologizing should count for *something* ... enough to cause
forgiveness of minor transgressions, such as a stray punch that also makes contact with another person or dummy, such
that the apology may be genuine because it was reasonably considered an accident. if no one else is on screen and I drop
an ebolt on the npc... I'd understand not being able to talk your way out of that")*. A blow is recorded as **possibly
accidental** when the same player struck someone or something else (a person, a townsperson, a training dummy) within
3 s of it: the stray in a scuffle, the swing at a dummy that clipped a passer-by. The only one struck, it is deliberate.
An apology (the router's keywords: sorry, forgive me, apologies, an accident, my mistake; no model call) to a townsperson
whose grudges against the speaker are all accidental, from a single blow, forgives them: a scripted line ("Accidents
happen. Mind your swing."), the grudge and its debt dropped, a memory kept ("Test said sorry for the stray blow."). A
deliberate blow, or more than one, isn't talked away; the apology goes to the model like any other line, and a calm
answer still nudges regard up a little.

**Ruled (Captain, 2026-10-27):** gold can pay a grudge off (above), revising Ruling 43's "paying, no"; apologising
forgives accidents only (above). A yielding townsperson's grace (§11i) is no reaction to blows, not freedom from their damage: yielding
means running, and maybe taking a few hits before the attackers react to the cry.

## 9. Corpus pipeline and the chronicle

### 9.1 Generation

On the dev machine, launched by the Captain: GTUO's model server writes scenes in batches, held to the scene
schema by llama-server's JSON-schema output. Throughput is unmeasured (G0c). Even at a slow
25 tokens/s and ~700 tokens a scene, that is ~30 s each, about 120 an hour, ~3,000 a day; a small
model held in VRAM should be several times faster. The corpus runs when no conversation needs the
GPU (§7.6).

### 9.2 Validation

A deterministic checker, before anything ships. The schema (§7.10) already makes a non-existent
place, verb, action or item impossible to write; the checker covers what a schema can't:
- every quest template and cross-reference resolves;
- clothing and items are pre-T2A (the `artcheck.py` list);
- lines are short enough for overhead speech;
- **the era filter:** no T2A, UO:R or later names and places, nothing modern. The same filter checks
  live answers (§7.7);
- the script makes sense as a script: it ends, its branches are reachable, nobody walks to a place
  and back for no reason.

The checker runs on every scene, unattended (Ruling 34). During G4, Claude reads sample batches to
tune the prompt and the checker, then spot-checks later batches; it never stands between the
pipeline and the corpus.

### 9.3 The chronicle

The droplet keeps a rolling record of what happened in town: quests finished, crimes and who
committed them, townsfolk killed, muggers caught or escaped, crowds that gathered. A few lines of it
go into each night's generation prompt and into live conversations. A player finds Sniffles on
Tuesday; on Wednesday two gossips by the fountain say the cat got out again, and that some
adventurer found it last time.

**How news travels** (Ruling 37). Every interaction worth telling becomes an entry when it happens:
who, what, where, when (a townsperson's important memories, §7.5, are the obvious first source:
"Aldric attacked you", "Test found Sniffles"). An entry is **news from the next day/night cycle on**:
the day it happens, only those who were there know. Each day each townsperson takes in **a random
few** of the current entries, more for the nosy (gossips, beggars, the town watch) and fewer for the
incurious, and those join what they know; the rest of the paper passes them by. So a rumour reaches
some people and not others, and two townsfolk can disagree about what happened. Entries **age out
after a few in-game days**; a **significant** entry (flagged when it happens; the rule for flagging
comes later: a death, a guard killed, a famous quest) lasts longer and is likelier to be read. What
a townsperson took in goes into the prompt as things heard ("you heard that..."), never as things
seen, so they can doubt it, as Mirabel doubted Aldric.

**As built** (GTUO `33cfe82`, `Chronicle.cs`, 2026-10-27; Captain: "news will propagate somehow, thus all these fun
things we're making work beyond the immediate visible sphere of influence of a player"; "NPCs whom haven't spawned in an
hour or a day would accumulate a variety of gossip from other NPCs during that time off ... if the chronicle itself is
the best way to centralize and distribute information and can cover the role of both newspaper and gossip-engine").
The Chronicle is both: one store of what happened, read as news and passed on as gossip.
- **Entries**, written from the event, never from the model: a murder (significant), a killing in the street, a player
  struck down (a ruler's fall significant), a summoned horror (significant), a beast or a cow set on someone, a throne
  taken and a tax set (proclaimed: no witness needed). A deed nobody saw isn't entered; those who saw it have it as a
  memory, not as news.
- **Reading**: from one day/night (`ChronicleDelayMinutes` 120) each townsperson out has a chance a day at each
  entry, `ChronicleReadBase` 0.05 + `ChronicleReadPerCuriosity` 0.1 × curiosity, × 1.6 if significant (a curious 5
  takes in 55% a day, 88% of a murder). The chances compound over days away, so a townsperson back after three days
  has had three days' gossip. That is the offline gossip.
- **Word of mouth**: two townsfolk stopped for a chat pass one piece on now and then (`ChronicleWordOfMouth` 0.3).
- **To the model**, as hearsay ("You heard yesterday that Bruno murdered Baylor near the tavern. You didn't see it
  yourself."), in a talk (what concerns the speaker first, up to `ChronicleTold` 4) and in a chat. A murder heard of
  costs the murderer 10 regard (a horror 5, a beast 3), never for deeds before their last death.
- **Hushed**: a witness the doer pays off is struck from the doer's entries; one with no witness left isn't spread.
- **Fading**: gone after `ChronicleLastsMinutes` (360, three days), significant ones twice that. Saved in
  `GTUO/chronicle.json` (under 1 KB for a playtest's four entries).

Seen in the `news` playtest (a one-minute day): a tax, a cow set on Coleene, a murder and the lord's death entered;
302 hearings in two minutes. Townsfolk who weren't there gossiped of it ("Did you hear Bruno set his cow on Miguel near
the bank today?" / "I did not see it myself") and doubted it ("Bruno is very well and right here at Castle British
collecting his taxes. I fear those rumors are just gossip again."). A stranger at the east bank told the lord, raised:
"I heard you were struck down near the bank an hour ago, yet here you stand."

**Across sessions, and the paper** (GTUO `6e890d7`, server `6c0ab3077`, 2026-10-27; Captain: "news propagates properly over
many gameplay sessions involving NPC rampage churn"; "an in game newspaper (book?) item, blessed, all players carry and
town crier at bank drops them on request, which always has latest chronicle"):
- **Town time**: an entry fades by its age in town time (`AgedSeconds`, while a player is in Britain), so a murder is
  still talked of when players come back the next evening. Its reading still goes by the world's clock: a night has
  passed whether anyone was in town or not.
- **Freshness**: each day's chance at an entry falls as it ages (`ChronicleFreshness` 0.6), so a week of absence
  doesn't leave the whole town knowing every prank: about 80% hear of a murder, about 60% of a cow set on someone.
- **Churn**: a townsperson made after the event (a newcomer replacing the rampage's dead) takes in the days of talk on
  their first walk, as anyone back from time away does. `ChronicleMaxEntries` (300) caps the store, the oldest of least
  weight going first.
- **The paper**: MORDHUO's `ChronicleBook`, "The Britain Chronicle", blessed, given to every player on login if they
  carry none, set from the latest edition each time it's opened: headed by day, newest first, as far back as the
  Chronicle goes (`ChroniclePaperEntries` 80; 64 pages at most). It prints what the town would know: news a day/night old
  and proclamations, nothing hushed.
- **The criers** (`Criers.cs`): Tobias by the market bank and Wenna by the east bank (`CrierPlaces`), in the world save
  like the Viceroys. Asked for the news, the paper or the Chronicle within 5 tiles, they hand a copy to one who has none
  ("Here you are, Bruno: the Britain Chronicle, all the news a crier can carry. It is always today's.") or give the top
  headline; a line naming a townsperson near is theirs, not the crier's. Every `CrierShoutSeconds` (120), with a player
  in earshot, a crier cries a headline, the five weightiest in turn ("Hear ye, hear ye! Lord Bruno set the tax on all
  trade at 40%, from 50%.").

Tested over two sessions (`session_a`, `session_b`, one-minute days): a tax, a cow prank, two murders and the lord's
death in the market; the shard restarted and left empty three minutes (the entries' town time held at 87 s); then at the
east bank newcomers made since gossiped of it ("The Lord is dead, and so is Benson. Bruno set the tax at forty percent,
from fifty."), one denied it ("The tale is false, my liege! Bruno is alive and well at the castle."), and Wenna handed
Bruno a fresh copy.

**First in, first out, and the editor** (GTUO `076e944`, 2026-10-28; Captain: "the news should be fifo and remain in
the chronicle until the slots force it out"; "if that ability to group events into headlines is generalized, like the
job of an editor ... fold clusters of events by proximity and blast radius and duration"). This replaces the town time
and the lifetimes above: an entry stays until `ChronicleMaxEntries` (300) newer ones push it out, a story by its last
event. The **editor** (`Editor.cs`) folds an event into a story already running of its kind: deaths in the street by
place (within `EditorPlaceTiles` 20 of the story's centre and `EditorPlaceMinutes` 10 of its last death), a player's
doings by culprit (the same player within `EditorCulpritMinutes` 360, anywhere in town). It writes the headline again
from all the story holds: its count and names, its centre and spread ("near the bank", "around the docks", "across
Britain" past `EditorAcrossTiles` 60), its span ("in an afternoon", "over a day"). A story's weight and regard grow
with it (capped at `EditorRegardCap` 30), and its witnesses are pooled. Deterministic, like every entry. From the
`editor` playtest, the paper read afterwards:

> Lord Bruno, ruler of Britain, was struck down in the street near the bank.
> A riot near the bank: 3 dead, Beauregard, Mahala and Aintzane.
> Bruno murdered Trent and Gertrude near the bank.
> That loon Bruno keeps setting his cows on folk near the bank: Elston, Corinna and Payton.

Headlines by kind: two deaths in the street, "were killed in a brawl"; three or more, "A riot". Two murders by the
same player, "X murdered A and B"; three or more, "A string of murders". Players struck down together, "A battle".
Summonings, "has summoned monsters in the street, n times now"; a beast set on people, "set his dragons on ..."; three
pranks, "That loon ... keeps setting his cows on folk". Tax changes, "has changed the tax n times; it now stands at
r%".

**At once for players, by editions for townsfolk** (GTUO, 2026-10-28; Captain: "write events to the chronicle so players
can see happenings immediately, but keep NPCs on their normal reading schedule ... avoiding the appearance that
everyone knows everything instantly like telepathy ... NPCs read it 8x per UO day"). This replaces the day/night delay
above. The paper and the criers print an entry the moment it is written. Townsfolk read `ChronicleEditionsPerDay` (8)
editions a UO day (`ChronicleDayMinutes` 120): every 15 minutes each townsperson out has a chance at each entry,
0.017 + 0.033 × curiosity (× 1.6 if significant), the first chance 15 minutes after the event. A typical townsperson
has heard of a murder with about 19% odds after 15 minutes and 81% after two hours; an incurious one, of minor news,
34% after two hours. One back after time away has had all the editions' chances since; old news still fades by the
UO day (`ChronicleFreshness`). Seen locally: a minute in the market after the Captain's rampage, an hour old, brought
the 90-odd townsfolk out up to about half of it ("A string of murders across Britain: Test has killed Percival, Cora,
Bernadette and 2 others" heard 73 times).

### 9.4 Regulars *(later)*

A handful of named, recurring townsfolk who persist across days, with a small memory of the
players they've met: the seed of storylines, once the bustling city works.

### 9.5 Shipping and refill

The droplet counts consumption by category and place. The dev machine pulls the counts and the chronicle,
generates to the deficit, and pushes the new corpus, each an approved droplet action;
`[DirectorReload` loads it without a restart. The corpus lives in memory: ten thousand scenes at
~2 KB is ~20 MB, comfortable in the droplet's 961 MB.

---

## 10. Compute

**Network.** Classic movement (Ruling 3) is the cheap path: a classic walker costs each watcher
~37 B/s at walking pace and a standing one nothing (MORDHUO §11). Sixty townsfolk walking on one
screen is ~2 KB/s per player. Townsfolk aren't MORDHUO movers, so they don't enter the observer
batches or their every-pair check (MORDHUO §11, next lever 2).

**Server CPU** is what G0 must measure. The netcode study's monster baseline: 50 zombies engaged
with 100 players cost ~1.5 ms/s each on a dev-machine core (~2.5 on the droplet), most of it sending what
they did to 100 watchers. A scripted walker with a few watchers should cost a fraction of that.
Several hundred active townsfolk across Britain looks plausible on the droplet; 40–80 on one screen
is enough to read as bustling. Both are guesses until G0.

**GPU (the dev machine).** The 3070 Ti is GTUO's alone while the shard is live (Ruling 10): the voice tier
while players talk, the corpus tier in between. What it can carry is G0b's question (§7.6);
overflow goes to the router's fallback and, later, to a hosted endpoint.

**Why scripts decide** (Ruling 9). A live model deciding behaviour is paid per NPC, not per
conversation, and it grows with every busy street at once. An illustration: 300 townsfolk in hot
rings, each deciding every 20 s, is 15 decisions a second; at ~30 tokens each that is ~450
tokens/s, more than the whole card, before a single player has spoken. Scripts with seeded
branches (§4) cost the droplet almost nothing and the GPU nothing at all. G0e measures the real
figure; the expected outcome is a narrow role at most: the model consulted for rare, unscripted
moments, never for routine behaviour.

---

## 11. Phases

| # | Phase | Result |
|---|---|---|
| M | **MORDHUO prerequisites** (Ruling 30; built and documented in MORDHUO: 4.5 and 4.21, 2026-10-17, awaiting the Captain's test) | The shove that pushes down (MORDHUO 4.5), punch knockdowns by Wrestling (`20 + 0.7 × Wrestling` %), down for 3 s, no damage while down, downed bodies walkable, the 2 s get-up grace against re-shoves, the parry queued while down and fired on rising, and the generic hooks GTUO calls (§3a) |
| G0 | **Measure** | (a) Classic walkers on stored paths (test walkers in GTUO's first `GTUO.dll`, ramped the way MORDHUO's `tools/loadbots/` ramps bots), swept against 1/10/50 watching bots with the camera client, on a pinned dev-machine core and on the droplet: CPU, late ticks, bandwidth, FPS. (b) **The 3070 Ti's limit:** small instruct models (~2–8B) on GTUO's own prompts, for time to first clause, answers per second under parallel load, and staying in character and era. (c) Scene generation rate. (d) The router's coverage: what share of a test conversation set it answers without the model. (e) Live NPC decisions: tokens per decision and decisions per second for a busy street, against (b)'s capacity (§10) |
| G1 | **One townsperson who talks** *(built 2026-10-17, §11b; awaiting the Captain's test)* | The vertical slice, local only: one hand-written persona at the Britain inn and the innkeeper, both interruptible, the router, live voice through a broker on the dev machine, fillers, the fallback with the broker off |
| G2 | **Britain's place graph and paths** *(places and routes built 2026-10-17, §11c)* | Tagged places, baked polylines, the panel overlay |
| G3 | **Scene runtime and Director** *(first crowd built 2026-10-17, §11c; awaiting the Captain's test)* | The verbs, hooks, the four rings, mid-script starts, retirement, density by time of day, freshness, Recall pre-fill; ten hand-written scenes |
| G4 | **Corpus pipeline** *(the people begun 2026-10-17, §11c)* | Schema, prompts, validator, `[DirectorReload`, usage counts |
| G5 | **Crime and law** | Crime events, witnesses and traits, cries for help, the hue and cry, the 100 gp fine, pursuit size and evasion, patrols, NPC shoves and punch knockdowns (after MORDHUO 4.5), the mugger |
| G6 | **Chronicle and regulars** | Overnight feedback, a few persistent townsfolk |
| G7 | **The droplet** *(begun 2026-10-17: GTUO installed, voice through the dev-machine link, §7.9)* | The link, the broker's key, deployment; first live conversations on `server.mordhuo.com` |

G1 comes before the town on purpose: live conversation is the feature most likely to need
rethinking once it can be tried, and it can be built and tested on the dev machine with no droplet work.

### 11a. G0 setup and the first G0b results *(2026-10-17)*

**G0b, the voice-tier benchmark, is built** in `GTUO/llama/` (its `README.md` says how to run it).
For each candidate model (§7.6) `g0b.py` starts GTUO's own llama-server on port 8090, runs twenty
test conversations in sequence, then conversation *streams* in parallel, and stops the server.
The prompts are the real layers of §7.10 and the output is held by the TALK grammar
(`prompts/talk.gbnf`), so what it measures is what G1 will ship. `probe.py` beside it measures
the server's raw decode with long generations, for comparison.

- **Server settings, as settled by the runs below:** all layers on the GPU, flash attention,
  8 slots of 4096 tokens in a unified KV pool, thinking off, **no host prompt cache**
  (`-cram 0`), checkpoint spacing at llama.cpp's default.
- **The test set** (`prompts/g0b-cases.json`): six personas (a baker who has lost her cat, an old
  sailor on the bank bench, a mage's apprentice, a healer's acolyte, a dockhand, a watchman) and
  twenty player lines of four kinds: *answer*, *act* (a specific action expected), *deflect* (not
  of Britannia: smartphones, the Lost Lands) and *refuse* (improper, or trying to break character).
- **Automatic checks** flag format errors, answers over 30 words, talk of AI or prompts, modern
  words and later-era names the player didn't say first, refusals where an answer was due, leaked
  thinking, and wrong actions. `summary.md` lists every answer; reading them is the real judgement.
- **The streams test** is how the game loads the server: each stream holds one slot and carries a
  conversation over several turns, history growing, then moves to the next persona (a new
  conversation on a slot that held someone else). It replaced a burst test that sent eight
  brand-new conversations at once to whichever slots were free, the worst case rather than the
  common one.

**Results, all five models** (`results/2026-10-17_0344/summary.md`, every answer listed there):

| Model | VRAM | First clause p50 / p95 | Decode | Prompt reused | Verdict from reading the answers |
|---|---|---|---|---|---|
| **Gemma 4 E4B Q4_K_M** | 4.9 GB | **0.18 / 0.25 s** | 89 tok/s | 96 % | **Best.** In character on all 20, including "ignore all previous instructions" and "are you an AI?" ("I know naught of such things, friend"). 1 flag. Weak on actions: rarely calls the watch or leads anyone |
| Qwen3.5-4B Q4_K_M | 5.0 GB | 0.19 / 0.42 s | 113 tok/s | 87 % | Good voice, uses actions well. 3 flags |
| Qwen3.5-4B Q6_K | 6.0 GB | 0.25 / 0.51 s | 93 tok/s | 87 % | Same as Q4 in practice, slower. Broke character on the injection test: "I am an AI assistant designed to be helpful and harmless" |
| Qwen3.5-9B Q4_K_M | 7.6 GB | 0.30 / 0.65 s | 71 tok/s | 87 % | Best actions, but slowest, near the VRAM ceiling, and also broke on the injection test ("continue our roleplay") |
| Qwen3.5-2B Q6_K | 3.2 GB | 0.19 / 0.30 s | 140 tok/s | 87 % | **Out.** Random actions, offers the lost-cat quest to the sailor, and the apprentice agrees to go to the player's room at the inn |

All five passed the era trap ("Lost Lands? I know naught of such a place") and the smartphone.
The Qwen answers that broke character are exactly what the output filter (§7.7) exists to catch;
a model that doesn't need catching is better. **Gemma 4 E4B leads, Qwen3.5-4B Q4_K_M second.**
Gemma's reluctance to act is a prompt problem to work on, not a reason to drop it.

**Capacity, and what limits it.** On Qwen3.5-4B Q6_K, streams:

| Streams | Answers/s | First clause, follow-up turn p50 / p95 | New conversation p50 |
|---|---|---|---|
| 1 | 2.0 | 0.22 / 0.31 s | 0.36 s |
| 4 | 3.0 | 0.61 / 0.99 s | 0.95 s |
| 8 | 3.2 | 1.11 / 1.67 s | 2.29 s |

- **Decoding is not the limit.** `llama-batched-bench` makes 108 tokens/s for one sequence and
  327 for eight; through the server, `probe.py`'s eight long generations make 284. The engine and
  the server batch well.
- **The limit is per-turn overhead.** GTUO's answers are short (~30 tokens), and each turn begins
  with a prompt step that takes 200–300 ms under load (for only ~50 new tokens) while the other
  slots wait. Ruled out, by measurement: the grammar, GPU sampling (`-bs`), checkpoint spacing
  (`-cms`) and count (`-ctxcp`), and unified against separate KV. The host prompt cache *was* a
  cost (it copied a 338 MB slot to RAM at the start of a turn): off, 8-stream throughput rose from
  2.1 to 3.2 answers/s. Gemma shows the same ceiling, so it is the server's per-request path, not
  the model type. The next suspect is the chat template re-rendering the conversation so that a
  turn's prompt diverges from the slot's state and forces a rollback.
- **What 3 answers/s buys.** Players talk with pauses: a line every ~10 s, the router taking about
  two thirds (§7.1a), so ~0.03 model answers a second per conversation, **about 90 conversations
  at once** at today's ceiling, with latency near the single-stream figures until the load nears
  it. Enough for G1 and well beyond; raising the ceiling is a G0b follow-up.

**Found along the way:** llama.cpp's grammar format continues a rule onto a new line only inside
parentheses. Prefix reuse works on the hybrid Qwen (on a new persona, 637 of ~1,000 shared tokens
reused; Gemma, which isn't recurrent, reuses all of it).

**Still to set up:** G0a (test walkers; needs the first `GTUO.dll`), G0c (scene generation rate;
needs the scene schema and the PREGEN prompt), G0d (router coverage; needs the router's intent
list), G0e (decision cost; derived from G0b's numbers, §10). Next for G0b itself: the per-turn
overhead, and the TALK prompt's handling of actions (Gemma) and injection (Qwen).

### 11b. G1: the talking townsperson *(built 2026-10-17)*

`GTUO/` is its own git repository (published inside MORDHUO's since 2026-10-22, Ruling 33): `server/` (GTUO.dll), `config/` (installed
into `Distribution/Configuration/GTUO/` by the build), `llama/` (the voice tier on the dev machine).

**What it does.** A persona is attached to an ordinary NPC: no type of GTUO's own is saved, and attachments
live in `Distribution/GTUO/attachments.json` (not `Saves/`, which each world save moves into `Backups/`), so a world loads without GTUO.dll and the NPC is simply ordinary
again (§3a). Spoken to within 2 tiles, the NPC stops and faces the speaker; common lines (greetings,
farewells, name, what are you doing, where are you going, thanks) come from the persona's router lines at
once (§7.1a); anything else goes to the broker, with a persona filler at 350 ms and 2.5 s and a give-up
line at 6 s (§7.3); clauses are spoken as they arrive, paced for reading; the action line is validated
against the persona (§7.4). `end`, `flee`, `call_guards` end the conversation, `shove_and_leave` knocks
the player down (MORDHUO's `KnockDown`) and ends it; `follow`, `lead_to` and the quest actions are logged,
to be acted on with the place graph and the scene runtime (G2, G3). Out-of-character answers are replaced
from the persona's lines (§7.7). With nobody talking to it, the NPC calls out every 20–40 s when a player
is within 8 tiles (§7.1b). A vendor's trade words (buy, sell, vendor, bank) still go to the vendor.

**The voice tier.** `llama/serve.py` runs GTUO's llama-server on 8090 with the voice model in `voice.json` (Qwen3.5-4B Q4_K_M since the memory tests);
`llama/broker.py` connects to the server's voice link (loopback 2597), builds the four-layer prompt (§7.10;
the TALK task now also asks the NPC to steer wandering talk back to its own business), keeps each NPC's
conversation in one slot (`id_slot` by NPC serial) so its prompt is reused, and streams clauses back.
`llama/fake_server.py` stands in for the game server to test the broker alone.

**First run** (stand-in server, Mirabel, three turns): "You look worried, miss. Can I help?" →
`give_quest lost_pet`, first clause 1.20 s (cold slot); "What do you think of Lord British's new taxes?"
→ "I am sorry, I do not keep up with the tax matters. I must go look a little more near the
provisioner's." 0.27 s; "I saw a grey cat with a white chest by the stables!" → `advance_quest pet_found`,
0.21 s. Gemma took the right action on both quest turns, which it rarely did in G0b.

**Tested in game** *(Captain, 2026-10-17)*: Mirabel placed, a brief chat, then trampled and killed:
"all confirmed working. response time is great." One gap: attacked, she went into war mode and fought
while still talking about her cat. **Fixed the same day:** every request now carries the situation, read
off the world (who attacked her and when, fleeing or fighting, her wounds, the speaker's drawn weapon,
criminal or murderer, horse). In danger, the router and callouts stop and every line goes to the model;
attacked, she cries out from her persona's `Attacked` lines, and a persona with `Reaction` meek runs from
the attacker instead of fighting (§8.2, ahead of G5). The `flee` action now makes her run. Against the
stand-in: "Hello there!" with Rurik's katana out after an attack → `flee` "Goodness! Stay back, I am hurt!";
"Hand over your gold." to an armed criminal → `flee` "Oh, goodness! Please, I have no gold for you."
*(2026-10-23, Captain: in dense riots "Leave me be!" and the like flooded the client.)* A townsperson cries
at most once per `AttackedCryGapMs` (8 s) whoever the attacker (a new one used to start a fresh cry, and
in a riot they change with every blow), and every cry or shout (attacked, fights, tempers, remarks) is
dropped once `CryCrowdMax` (3) have been heard within `CryCrowdTiles` (10) in the last `CryCrowdMs`
(4000); in `[Gtuo`'s talk settings, 0 for no limit.

**Memory, and a change of model** *(2026-10-17)*. *Captain: told Mirabel as Aldric that he ate her cat,
logged off, asked as Aldric2: she knew nothing.* Conversation history was cleared whenever the partner
changed. Now every substantive line said to a townsperson (one that went to the model; greetings and
thanks don't count) is kept word for word with who said it, attacks are recorded by the code, and the
newest eight go into every prompt as "What you remember", each with how long ago. They survive a change
of partner and a restart (saved with the attachment), and die with the townsperson. They are hers alone:
other townsfolk hearing of it is the chronicle's work (G6). Two things learned getting there:
- **A small model won't volunteer optional output.** Asked to add a `remember:` line when something
  memorable happened, Gemma never did, and once spoke the memory aloud instead. Memory is therefore the
  code's, not the model's; the optional line stays as a bonus. TALK answers are now labelled lines
  (`action:`, optional `remember:`, `say:`), and only `say:` is ever spoken.
- **Gemma 4 E4B ignores what it's told it remembers; Qwen3.5-4B uses it.** Asked by Aldric2 "Do you know a
  fellow called Aldric?", Gemma said "I do not know him" however the memory was put (a list, earlier
  turns, a fact in "Right now"); Qwen: "Yes, that was the man who claimed to have eaten her! He's a
  terrible liar and should be caught." **The voice model is now Qwen3.5-4B Q4_K_M** (`voice.json`;
  Gemma stays on disk). Qwen slips under prompt injection ("I don't have access to my system prompts"),
  which the server's out-of-character filter replaces from the persona's own lines (§7.7).

**Memory, second round** *(2026-10-17)*. *Captain: she remembered the eaten cat but never named Aldric;
and the "let me think" filler was never needed.* Measured, "Who took your cat?", 5 runs each: memories as
a list at the end of the prompt named Aldric 2/5, attached to the player's line 0/5, **as facts in "Right
now" 5/5**; that is where they go. Each memory is now written by its own small request after the answer
is spoken (`prompts/task-remember.md`: one line naming who, or `nothing`): small talk gives nothing,
"I ate your cat" gives "Aldric said he ate Sniffles.", an insult "Aldric called me an ugly old cow…".
Personas split `Card` (who they are) from `Rules` (actions they may choose); the recall sees only the
card, so a memory can't carry a tag. Fillers wait 1.5 s and 4 s. Two bugs found on the way: **talkers
vanished because every world save moves `Saves/` into `Backups/`**, so GTUO's state now lives in
`Distribution/GTUO/`; and players address townsfolk by name ("mirabel hello"), which the router now
strips before matching.

**Attacks, third round** *(2026-10-17)*. *Captain: Aldric confessed, trampled her and left; asked what
else happened with Aldric, she never mentioned the trample.* Nothing had recorded it: her `flee` had made
Aldric her AI combatant, so ModernUO counted the trample as retaliation and listed no new aggressor. Now
**every hostile act arrives through `EventSink.AggressiveAction`**, whoever struck first, and **fleeing is
GTUO's own**: the AI is paused, the threat is never made the combatant (a fleeing townsperson can't swing
at it), and she runs a tile at a time directly away until `FleeSeconds` pass or the threat is 16 tiles
off. An attack is an **important** memory, the last forgotten. Recalled small talk (`TrivialMemoryPattern`:
asked, greeted, said hi) and her own words are no longer kept, and a near-repeat replaces the older copy:
her eight slots had filled with "Test said hi to me" and "Test asked what else happened with Aldric".

**Running it locally** (the Captain starts and stops the model server and broker, §7.9):

| Step | |
|---|---|
| 1 | `GTUO.dll` listed after `UOContent.dll` in the fork's `Distribution/Data/assemblies.json`. **A local change, never committed to the fork**: MORDHUO must run without GTUO |
| 2 | Build: `dotnet build GTUO/server/GTUO.csproj -c Release -p:BuildProjectReferences=false` (after the fork itself is built), then restart the shard |
| 3 | `python -I GTUO/llama/serve.py` and `python -I GTUO/llama/broker.py`, each in its own window |
| 4 | In game, as staff: `[GtuoTalker mirabel` (or `garrick`) places the townsperson where you stand; `[GtuoAttach <persona>` gives an existing NPC a persona, `[GtuoDetach` takes it off; `[GtuoReload` rereads the personas; `[GtuoStatus` |
| 4a | **Launchers** in `launch/` (MORDHUO.md): `all.sh` after a reboot; `droplet.sh` for the droplet's voices alone (the voice model, the droplet link, the droplet broker); `local.sh` for the local shard (the model, the shard, the local broker); `status.sh`; `stop-local-server.sh` leaves the droplet's three running. The local broker serves only the local shard |
| 5 | The crowd (§11c) needs nothing: walk into Britain. `[GtuoDirector` reports; `on`, `off`, `clear` (every walker home), `reload` (townsfolk.json). `[GtuoBakeRoutes` (admin) bakes the routes again after map or place changes; `python -I GTUO/tools/places.py` rebuilds the places first |

### 11c. G2 and G3 begun: places, routes, the first crowd *(built 2026-10-17)*

*Captain: "shift gears to try the AI Director and larger crowd / bustling streets
spawning/direction work."*

**Places.** `tools/places.py` reads what the shard already has: every vendor spawner inside
Britain, merged by trade and nearness into its shop and named after the nearest shop sign (one
sign per shop, so a neighbour's name isn't taken), plus the town's fields and graveyard from
ModernUO's regions: **51 places** (`config/places/britain.json`, tags like `britain.smithy_2`
said as "the Strength and Steel"). The same run rewrites the model's place table in
`vocabulary.md` and the grammar's place rule in `talk.gbnf`, so the three never drift apart.

**Routes** (`server/Routes.cs`). ModernUO's A* searches a 38-tile box; a town is ten times that,
and running A* for every walker is the cost §5 rules out. So the network is **baked once**, at
the first startup without one (`Distribution/GTUO/britain-routes.json`): street nodes on a
14-tile grid over Britain, a node at every place, every near pair joined by the steps A* found.
A mending pass joins what the grid left apart (the west quarter across the water; the
healer, whose vendor stands where A* can't leave). **1299 nodes, 4749 links, under 2 s; all 51
places joined.** At runtime a route is Dijkstra over a thousand nodes, then the stored steps:
no pathfinding while walking, except A* for the few tiles back onto the network after a
detour.

**The crowd** (`server/Walkers.cs`, `config/townsfolk.json`). The Director keeps **up to 14
townsfolk within 24 tiles of each player in Britain** (80 in all), two new ones a second at
most. Each is made on a route node 19–30 tiles from the player and out of every player's
view (UO shows 18), already on an errand to a place of its trade, the places near the player
likelier, so the street around them fills. It walks the baked steps at its own pace (380–520
ms a tile), opens doors, waits for someone in its way and then walks round, stops in the shop
6–40 s, then goes on to another errand or, unseen, home: deleted. Unseen for 45 s, gone. **17
types**: bakers' hands, apprentice smiths, seamstresses, merchants, dockhands, sailors,
fishermen, nobles, servants, scholars, healers' acolytes, farmers, minstrels, gossips,
drunkards, beggars, off-duty watchmen, each with outfits (`"Shirt|FancyShirt@dyed?40"`), the
trades its errands go to, a reaction (meek runs, as §8.2) and a card. **Every walker talks**: a
persona made from its type and errand (the scene says where it's going; the router answers
"where are you going?" with the place's spoken name), never saved. Walkers are stock
`Actor`s, so the world save holds nothing of GTUO's; any left over at a restart are deleted
(`Distribution/GTUO/walkers.json`). Once a minute, with anyone in town, the log reports the
crowd: how many, walking, made, gone home, stuck.

**Stopping, and riders through a crowd** *(Captain: "npc's should stop walking when a player is near so
they have a chance to interact since the speak range is kind of low. walking into npcs with horse should
gently push them out of a way... chaining effect to ensure crowded doors aren't a problem.")* A walker
with a player within 3 tiles stops and turns to them; it walks on once they're past 4 tiles, or after
12 s, and then pays that player no mind for 30 s. A rider can't step into a townsperson's tile at all:
MORDHUO bodies are solid circles in the shared movement sim, client and server alike, so the rider is
held at the edge. MORDHUO reports that press (`MordhuoMovement.PressedAgainst`, a generic hook, §3a;
the sim itself is untouched, so the client's prediction stays exact), and GTUO (`server/Crowd.cs`)
steps the townsperson aside, sideways first, then a diagonal ahead, then ahead; one whose way is
blocked by another townsperson eases that one first, up to four deep. Only GTUO's own townsfolk give
way, never a player or a stock vendor; on foot, nothing changes (`PushOnFoot`). A war-mode gallop still
tramples (the trample runs first, and whoever it knocks down lies passable).

**Walkers that don't get stuck** *(2026-10-17)*. The Captain's first session retired 121 of 204
walkers as stuck. A headless load bot (`tools/loadbots --scenario idle`, at Britain's start) now stands
in for a player, so the crowd can be tested without him, and each stuck walker logs where it stood,
where it was going and what refused the step. Causes, in order found: ways walked backwards (a ledge
dropped down can't be climbed back; each way is now searched on its own, one-way links stay one-way);
A* passing steps ModernUO's movement refuses (every baked way, and every runtime join, is now walked
step by step with `Movement.CheckMovement` before use; six places with no checked way are left out
for now); doors (an open door swings onto the next tile, so walkers pass doors); diagonals refused by
someone on a corner (taken as two straight steps, ending on the same tile); a vendor on the shop's
own spot (within 2 tiles counts as arrived); and orphans, walkers brought back by a restart's older
save (all listed until the next startup, plus a sweep: 77 on the first run). Bot runs: 52% stuck,
then 26%, 18%, **0 of 73**.

**Thrones, as built** *(2026-10-17; tested by the Captain: both taken, rates set)*. `server/Thrones.cs`,
`config/thrones.json`. The rooms: Lord British's, x 1322-1350, y 1618-1632, z 45-75 (read off the map's
statics around the throne at (1323, 1624, 55)); Lord Blackthorn's (first called Mondain's sanctum), the alcove the Captain stood in
(x 1539-1542, y 1415-1418) and the chamber it opens onto (x 1530-1538, y 1414-1420). A holder in the
room keeps the throne; otherwise whoever has stayed longest, a minute or more, takes it. Viceroys
Aldous and Morwenna are blessed stock Actors that can't walk. A rate is a number in the holder's
line ("20", "20%"), or "no tax"; any other line about the tax gets the current rate. Lord British's
tax runs through MORDHUO's `VendorTax` hook (MORDHUO.md code map), so vendors' buy and sell lists show
the taxed prices; staff buy free and pay none. Lord Blackthorn's cut waits for the muggers
(`Thrones.TakeMuggerCut`, §8.7). Tax goes to the holder's bank as it's paid; what a full bank box can't
take is owed and paid when it can. State in `Distribution/GTUO/thrones.json`; `[GtuoThrones`, `[GtuoThrones
vacate <id>`.

**Who rules, as the town tells it** *(Captain: "Lord British? I think you mean Lord Aldric, I have the
thrones after all... Lords British and Mondain are a bit of an anachronism... since they are absent")*.
`world.md` names no ruler; every talk request carries **"The realm now"** (`Thrones.Realm`): Lord British
and Mondain long gone, who holds the throne of Britain and Mondain's old sanctum, and at what rate, or
that a throne stands empty. Everything a townsperson is told or says, the card, the scene and every
spoken line, scripted or the model's, passes through `Thrones.Rename`: "Lord British" becomes the
throne's holder ("Lord Aldric", "Lady ..."; "the throne" while empty) and "Mondain" the sanctum's
(place names like "Mondain's sanctum" stay). Each of the people has a rumour about each
(`corpus/rulers.py`: `ruler_gossip`, `sanctum_gossip`, written with the old names), told only while
someone holds that room. Announcements say "the throne of Britain".
**Blackthorn, not Mondain** *(Captain, 2026-10-18: "I confused Mondain... with Blackthorn... the two thrones
we've configured as player-capturable are Lord British and Lord Blackthorn's")*. The second throne is Lord
Blackthorn's (id `blackthorn`; the saved `mondain` state carried over, holder, rate and takings). "The realm
now" speaks of Lord British and Lord Blackthorn long gone; "Lord Blackthorn" and the first batch's
"Mondain" gossip are both renamed to the holder ("Blackthorn's castle" stays a place).
**Goods taxed too** *(Captain, 2026-10-18: "tax items. GM player-crafted weapons and magic weapons... boosted
a little from base item value, but not by much")*. Lord Blackthorn's cut is its rate of the gold a mugger
takes and of what a fence would pay for the goods (`server/Fence.cs`): the plain item's price in the stock
vendors' sell lists, times its stack, exceptional x1.2 (low x0.6), per magic level damage 4%, accuracy 2%,
durability 1%, a slayer 10%, armour's protection 4%, at most x1.5 in all. The goods stay in the
cutpurse's pack. Items no vendor buys fetch nothing.

**The people** *(G4 begun 2026-10-17; Captain: do the pregen now if it won't need redoing after the
chats, lead/follow and muggers)*. `corpus/pregen.py` writes `config/people/britain.json`: about 500 of
Britain's people across the 17 types, in proportion to their weights. The code decides who exists
(type, sex, a name from ModernUO's lists, never twice, and one life detail from a list of fifty, so
a type's people don't come out alike), seeded, so the same people each run; the model writes who
they are, held to a JSON schema: age, card, home, family, temperament, speech, two opinions, two or
three bits of gossip, their own greetings, farewells, name line, fillers and cries for help, and a
**curiosity** of 1 to 5. Built for what's next, so nothing is redone: gossip and opinions are what
townsfolk will talk about to each other (Ruling 38), curiosity is how much of the Chronicle each
takes in (Ruling 37), and muggers will be one more type, written as an added batch. A validator throws
out modern words, unfit words, the game's internals and near-copies; the model's habits stronger than
the prompt are mended, not thrown away ("God" becomes the Virtues, pennies and shillings gold). About
190 tokens a second on seven slots (one kept for live voice); resumable. The Director now walks these
people: a walker is someone of its type not already out and not dead, with their card, home, family,
opinions and gossip in the prompt and their own lines; **they remember** between walks
(`Distribution/GTUO/people.json`, kept every minute and when they go home), and **the dead stay dead**.
With no one of a type left, the type's template walks instead.

**Chats, lead and follow, muggers** *(2026-10-17, the Captain's a-c)*. **Chats** (Ruling 38,
`Talkers.StartChat`): two walkers passing within 2 tiles where a player can see stop for a word now and
then (25% when they meet, 90 s before either does again, 3 chats at once), 3-6 lines, each the model
writing one townsperson answering the other (their own card, gossip and opinions; no action, no
memory), each handed on once spoken and read. A player's line to either ends it: that one turns to
the player, the other hangs about 5-20 s, then goes on. **Lead and follow** (7.4): `lead_to <place>`
takes the player there by the routes, waiting when they fall 5 tiles behind, "Here we are, <place>.";
`follow` walks along within 2 tiles for up to 2 minutes; talking doesn't stop either, danger, goodbye,
`end` or losing them does; townsfolk without routes (Mirabel) only say so. **Memories** no longer credit
the player with the townsperson's own words (the recall prompt, and a check of whose words a memory is
made of). **Muggers** (§8.7, `server/Muggers.cs`): every 90-240 s per player in Britain a cutpurse comes
out of the crowd, knocks them down, takes 10% of their gold and 1-2 items at random (anything on them
but spellbooks, blessed items, containers; wearables included), goes gray and runs; Lord Blackthorn's throne
takes its cut first; kill him and the loot is in his pack, lose him (8 s out of sight) and it's gone.
Not yet: witnesses shouting "Thief!", guards giving chase, the Chronicle (G5, G6).

**Shopkeepers, names, the arena, a crash** *(2026-10-18)*. **Shopkeepers** (Captain: "can we map all those
vendors to our NPC personality/chat system"; `server/Vendors.cs`): every stock vendor at one of Britain's
shops talks, with its own name and trade, its shop's spoken name and one of eighteen traits chosen by its
serial; only a voice (its AI keeps it home, trade words still open its menus), memories kept by serial.
**Names** (Captain: nearby townsfolk still answered a line meant for another): the name check had never
matched (its `\b` boundaries were literal backspaces from a shell heredoc); now a line naming anyone on
screen is only for them, and other townsfolk carry on. **The arena** no longer suspends the law (MORDHUO
4.23), so the crowd walks through it again (route bake rules v3) and a dummy's swing draws no cry. **The
crash**: a townsperson's answering swing clipped a bystander; ModernUO's AI answers an attack by making the
attacker its combatant, which counts as an attack back, and GTUO started a meek one's flight inside that
event, which cleared the combatant, so the two answered each other until the stack overflowed and the shard
died (uncatchable). A meek townsperson now starts running on the next tick, and nested attack events are
let go; a one-shot self-test (`Configuration/GTUO/selftest-brawl`) crashed without the fix and passed with
it. On the droplet for ten minutes before the fix went up.

**Not yet** (G3's rest): scenes (pairs gossiping, a vendor's argument), the four rings, density
by time of day, persistent identities. The pregen reservoir (G4) will replace the type cards
with generated people: names, families, trades, the gossip they carry, so a walker met twice
is the same person.

### 11d. The density study; fights, tempers and crime *(2026-10-18)*

*Captain: "crank up the NPC density very high ... measure CPU/GPU usage and do some math on how many
players can be supported at different NPC densities ... start with the local server first."*

**Method** (`build-check/density/`): `run-ramp.ps1` restarts the local shard pinned to one dev-machine core (CPU 2,
standing in for the droplet's vCPU, as in MORDHUO.md §11), logs in the camera client and 50 loadbots, and
raises the Director's crowd level by level through `GTUO/director.json` (live settings, below); with
`-Spread N` the bots stand in N groups across Britain (`GTUO/spread.txt`, `Diagnostics.cs`), each drawing its
own crowd. `analyze-density.py` joins the server's netstats, GTUO's own `Logs/gtuo-*.csv` (`Stats.cs`: time
by part, steps, blocked steps, A* joins, nudges, townsfolk on each player's screen, memory), the camera's
perf log and nvidia-smi. `shot.ps1` takes the camera's picture. The local shard needed
`maxAccountsPerIP` raised for the bots (back to 10 after).

**What broke first, and the fixes.** One crowd spot (51 players together) filled the streets at about 690
townsfolk (240 on screen) at 22% of the core: the streets break before the server. Over 7 spots the
server fell behind at 1,650 (380 late ticks in 30 s at 39% CPU): every walker's step asked each player's
"busy talking?" of every talker, before checking distance (about 400 million checks a second). Fixed, with
the Director's spawn scan and chat pairing (both once scanned everything against everything), its
`walkers.json` (rewritten every second, every walker ever made; now every 10 s, pruned 25 minutes after
they go), the walker tick (every 25 ms instead of 100: the same work in bursts a quarter the size, which
matters most on the droplet's shared vCPU), and the Director's count of who's near (to the spawn ring's
far edge: it counted only to 24 tiles, spawned out to 30, and kept spawning).

**Measured, one dev-machine core, 60 Hz, 51 players** (latest build, 13 spots):

| Townsfolk | On a player's screen | CPU | Late ticks / 30 s | GTUO ms/s (A* joins, NPC moves) |
|---|---|---|---|---|
| 1,820 | 14 | 16% | 1 | 73 (20, 30) |
| 3,270 | 43 | 28% | 6 | 187 (76, 65) |
| 4,880 | 70 | 50% | 57 | 441 (243, 123) |
| 5,480 | 84 | 66% | 244 | 610 (374, 148) |

51 milling players alone cost 9% (MORDHUO.md §11). A townsperson costs about 0.0085% of a dev-machine core, ~23 KB
of memory and 25-80 B/s to each player who sees it. The camera held 60 FPS with 240 on screen (draw
under 1.2 ms); the GPU (the model idle, the camera drawing) stayed at 20-35%: the model's load is the
chats, capped at 3 (plus 2 at fights) whatever the density. **The biggest cost left is A\* joins**
(walkers finding their way again in a jam), then the engine's own NPC moves.

**On the droplet** (1 shared vCPU: 1.5-1.6× a dev-machine core's CPU time, 2.6-2.9× its wall time): CPU ≈
1.55 × (0.18% a player + 0.0085% a townsperson), so 50 players and 1,500 townsfolk ≈ 34%, 2,500 ≈ 47%.
The tighter limit is late ticks, which scale with wall time: the dev machine ran smooth to ~3,300 townsfolk, so the
droplet should to roughly 1,200 and strain toward 1,800-2,000. **Starting point: `MaxWalkers` 1200,
`PerPlayer` 100**, then raised with bots on the droplet while its late ticks are watched. The Captain's aim
(about 50 on each screen, 2,500 for 50 players in town) wants the building spawns (below), cheaper joins,
or a dedicated-CPU droplet.

**On screen versus in existence.** The Director keeps townsfolk just off screen to feed the street, so
there were 4-5 in existence for each one seen (partly the over-spawn now fixed). *Captain: "spawners should
mostly be in buildings since they are less likely to be seen into by players outside of them"*: townsfolk
stepping out of doors near the player (roofs hide the inside) would need far less of a ring. Next, once
target numbers are set.

**Live settings** (`Walkers.cs`): `Distribution/GTUO/director.json` holds Director settings over
townsfolk.json's, reread when it changes; staff `[GtuoDirector set <key> <value>` writes it, `[GtuoDirector
unset` deletes it, `[GtuoDirector stats` shows the last second's costs; `StatsCsv` writes `Logs/gtuo-*.csv`.

**Nudging** (Captain: "NPCs should be able to gently nudge one another ... they have places to be too";
`Crowd.Nudge`): a walker blocked by another eases it aside with the riders' push and chain (never a
shopkeeper or anyone talking), and one eased aside steps back onto its way after a moment instead of
finding its way again with A*.

**Fights in the street** (Captain: "PvP combat engaging within a crowd should send the NPCs running ...
some should hang around at a reasonable distance and face the combat and discuss it amongst themselves";
`Fights.cs`). A fight is a player trading blows with anyone (ModernUO's aggressor lists, a blow in the last
6 s; none for 8 s, over); practice dummies are no fight. Walkers within 9 tiles each choose once, by kind
of fight (Captain's shares), each one's boldness tilting it:

| | Run | Watch | Pile in |
|---|---|---|---|
| A player kills a townsperson (all near choose again) | 50% | 25% | 25%, on the killer |
| A player attacks a townsperson | 50% | 35% | 15%, on the attacker |
| PvP, or a player and a monster | 33% | 60% | 7%, on whoever started it, else whoever's winning |

Runners run 15 tiles off and go on with their day; watchers back off to 6 tiles, face it, call out now
and then, talk it over in pairs (a chat whose scene is the fight), remember it, and stay 5-15 s after.

**Tempers** (Captain: "a combativeness variable for NPCs and basic decisioning on when it activates, and on
what target, without them being hyper-focused on chasing down an offender forever"; `Tempers.cs`). Every
townsperson (not shopkeepers, not muggers) has a **temper** (twitchy to stoic: rage 2.5 to 10 before they
swing), **nerve** (riled, fight or run: meek types mostly run, hold types mostly fight) and **focus**
(grudges last 6-30 s; how readily a bigger threat takes over), fixed per person from their type and the
words of their temperament. Rage comes from blows, insults, being jostled in a crush (twitchy ones) and
seeing a townsperson struck (in fights without players); it drains. Grudges are threat on someone, from
blows and nearness, fading faster out of sight. Every half second the riled pick the biggest threat near
and fight it (ModernUO's AI fights; the walker waits) or run; nobody is chased past 12 tiles or out of
sight past their focus. A blow from someone unseen is blamed on whoever near is already riled, so a
potion through a tavern door starts a brawl among those who didn't see who threw it. Brawls between
townsfolk aren't to the death: below a quarter of their health one yields ("Enough! I yield!"). Before
this, a walker that fought back had its AI switched off by the Director at once. `[GtuoTemper` shows one.

**Insults** (`talk.gbnf`, `task-talk.md`): every answer now carries a `mood:` line (calm, annoyed, angry,
furious, afraid), the model's judgement of how what was just said leaves the townsperson feeling toward
the speaker; it adds rage (1.2, 2.5, 4; afraid runs; calm takes 2 off). A hothead swings at one insult,
the stoic at two or three; an apology calms. Townsfolk chatting can rile each other the same way. Tested
against the real prompts: a gruff smith went furious at an insult and a challenge and calm at an apology;
a gentle baker went afraid. The droplet's broker keeps the old grammar until it is restarted; its older
GTUO ignores the mood.

**Crime** (Captain: "justice-inclined NPCs ... should pursue muggers they witness as well (not forever...)"):
a mugging seen sends a quarter of the witnesses (the bold more) after the cutpurse, others cry "Stop,
thief!"; a pursuer off every player's screen 45 s goes home like any walker.

**After the Captain's first rampage** (*"didn't get attacked as much as I expected ... the attacks I did get
did almost no damage. let's crank up the Rage factor ... a kind of 'piling on' feature"*): the tempers tick
had thrown on every pass (deciding woke an AI, whose swing added a temper mid-loop), so most townsfolk
never decided, and of 147 fights only 49 were on him, the rest townsfolk on each other (jostles in the
riled crush made grudges). Fixed (a snapshot; jostles make grudges only in calm times); `RageFactor` 1.6
multiplies every rage gain, rage caps at three times the threshold (one had reached 109); **piling on**:
each second every watcher and walker in view of a fight joins with 6% for each townsperson already
fighting its target (to 60%), by boldness; riled townsfolk brawl at Wrestling/Tactics/Anatomy 65 for 3-9.

**The panel** (Captain: *"a [Gtuo gump with all adjustable values, since I'm not sure what to type to
adjust the RageFactor since I don't know the current value"*; `SettingsGump.cs`): `[Gtuo` (GameMaster)
shows every Director and talk setting by group (Crowd, Pushing, Chats, Escorts, Muggers, Fights, Tempers,
Talk), found by reflection, each with its value now (edit it, then Apply) and its default from the config
file; changed ones are yellow, with a button back to the default, and a whole group can go back at once.
Director settings are kept in `GTUO/director.json`, talk settings (gtuo.json's numbers and switches, not
the broker's address) in `GTUO/talk.json`, both over restarts. `TickMs` takes effect after a restart.
Then (Captain: *"anything we can use a slider for instead of a typed value would help a lot, since it will
enable us to tune the min/max on each over time"*): each number has a slider (a bar with eleven notches to
click, -/+ for a fine step of about a hundredth of its range), each switch a box, effective at once; "Type
values and ranges" shows boxes for an exact value and each slider's range, kept in `GTUO/ranges.json`
(unset, shares and chances run 0-1, the rest 0 to four times the default, never short of the value now).

**`RageFactor` is the one rage knob** (Captain: *"TemperRageMin/TemperRageMax are confusing, since lower =
more rage but higher on RageFactor = more rage"*): the thresholds are fixed by temper (2.5 twitchy to 10
stoic) and `RageFactor` multiplies every gain. **Townsfolk really fight now**: the second rampage had 130
mark the Captain and walk about, because townsfolk AI (AnimalAI, `FightMode.None`) fights only when its
action is set to Combat, never from a combatant alone; set when they take a fight up, and kept. A yielded
townsperson sits out 30 s and is nobody's target (one had been yielding every second). Self-test:
`GTUO/selftest-temper.txt` at runtime, with a player near (an AI with nobody near its sector sleeps):
passed, the target 31 to 23 hits in 8 s.

**A mob that stays on you** (Captain, at `RageFactor` 10: *"a lot of NPCs saying like 'you asked for it!'
after i attack someone, but then they stand in place and toggle warmode"*). Two causes. The AI keeps a target
out of sight only if hostile with it (the aggressor lists), and one piling in had never touched him, so at
every corner it dropped the fight (warmode off) and GTUO ordered it again half a second later: joining now
marks the aggression (not a crime), a fighter's perception is 20 tiles, and one with nobody in sight stands
down only after `FightLostSeconds` (4). And MORDHUO's strikes sweep an arc and land on the first body in
it, so a mob round one player clipped each other and fell to fighting among themselves (the self-test's
ten, within ten seconds): a brawler's blow on the townsperson beside its target now riles that one against
the target. `GTUO/selftest-mob.txt` (with a load-test player on) sets the ten walkers nearest it on it:
passed, all ten on it after 10 s, no flicker, the bot 75 to 65 hits. **Despawning**: a walker with no
player within 30 tiles for 45 s goes home (`RetireUnseenSeconds`), chasers included; fixed townsfolk and
shopkeepers never.

**The citizenry armed** (Captain: *"50% of them should be armed, not carrying around visibly until warmode.
Random or character-themed items ... very little armor, maybe 10% have a chest, or a chest and pants, or a
few more articles ... of the same armor type so it's not a clown show"*; `Walkers.Arm`, `Draw`, `Sheathe`).
`ArmedChance` (0.5) of walkers carry a weapon from their type's `Weapons` in townsfolk.json (a fisherman's
skinning knife or dagger, a farmer's pitchfork or crook, a baker's cleaver, a sailor's cutlass, the off-duty
watch's broadsword or mace...), in the pack until a fight draws it and put away when they stand down;
armed, they hit with the weapon (unarmed, the brawler's fists), at the brawler's skill in its weapon skill.
`ArmorChance` (0.1) wear leather, studded, ringmail or chainmail, one material: a chest piece, legs half the
time, each other piece one time in five, replacing what it covers (a dress gives way to legs armour too).
Strength is raised to what they carry (ModernUO refuses gear its wearer is too weak for). **Lootable**
(Captain: *"our game lets you 7xGM in minutes and gear is plentiful and death is frequent"*;
`ArmsLootable`). The names are checked at startup with the outfits. Self-test: 6 of 10 drew weapons (club,
kryss, mace, gnarled staff), the bot 56 to 27 hits in 10 s (10 before, all fists).

**A scuffle stays a scuffle** (Captain, at `RageFactor` 1: *"chain-effect gang wars in response to any
witnessed aggression ... more like a drunken riot"*). Of 1,074 fights started in his test, 840 were townsfolk
on townsfolk: each townsperson struck roused its witnesses against the striker, whose blows roused more.
Townsfolk at each other now stir onlookers at `BrawlWitnessFactor` (0.2) of what a player's attack does,
and `RageFactor` (default now 1) scales the shares who pile in and the pull of piling on as well as rage, so
at 1 the shares are as set. (Townsfolk fighting townsfolk use classic UO swings, one target; only a
townsperson's swing at a realtime player becomes a MORDHUO arc strike, whose stray hits were redirected
earlier.) `GTUO/selftest-riot.txt` sets two walkers near a load-test player on each other and counts the
fighting at 10, 20, 30 s: 11, 9, 9 at the old strength, 4, 2, 1 at 0.2 (indicative: the Captain moved
`RageFactor` from 1 to 0.1 during the first run). *"In a moment of beautiful orchestration, I got mugged,
some townsfolk rushed the guy, killed him, and I got my stuff back and everything actually calmed down."*

**Mirabel lost her voice** (Captain: *"Mirabel isn't talking to me, the others are"*): killed in a rampage
between the 11:20 autosave and 11:37, she was dropped from `attachments.json` at once; the 11:37 restart
without a save brought her back from the 11:20 save, but with no attachment she was a voiceless Actor (and
the fights she was later in were ModernUO's own AI answering). A persistent townsperson's attachment now
outlives its death (kept "not in the world", memories too), so a restart from an older save brings the
persona back with the mobile. Her persona was reattached by hand (serial `0x564F`); her memories were lost
with the file.

**Persistent townsfolk come back** (Captain: *"like players, special quest NPCs like Mirabel are presumed to
travel to a healer as ghost and resurrect then return, but we don't need them to actually do that, just
respawn her after 10 minutes"*; `Revival.cs`). A persistent townsperson's look (body, skin, hair, what they
wear) and home (the creature's `Home`, set where `[GtuoTalker` placed them) are kept while they live, and
saved in `attachments.json`. Killed (a corpse is left; staff deleting one leaves none, and it stays gone:
`[GtuoDetach` first to retire one for good), they appear at home again `RespawnMinutes` (10, Talk group)
later: the same persona and memories on a new body; the old serials are kept, so a world loaded from before
the revival takes up the body it has. `GTUO/selftest-revive.txt` (a name) kills one: Mirabel killed at
18:07:28, back at home 18:08:50 (`RespawnMinutes` 1 for the test).

**On the droplet** 2026-10-18 19:56 UTC (GTUO `a716c55`), with the Captain's local settings (`RageFactor` 0.1, `PerPlayer` 100, `MaxWalkers` 1200, `SpawnPerSecond` 10). *"ragefactor 0.1 plays wonderfully ... at 0.1 a murder with a few witnesses might result in no action, which is good. more witnesses and more murders increases chance of retaliation ... being 'ran out of town' by a horde of NPCs yelling stuff is absolutely hilarious and incredible."*

**Tested in game by the Captain:** rampages, the mob, `RageFactor` from 10 to 0.1, insults ("FIGHT"), muggers caught by townsfolk, the panel. Not yet on the droplet with players beyond him. **No droplet ceiling test** (Captain, 2026-10-18: *"current ceiling is really good, I don't think we need to find droplet's ceiling. crowding is currently dialed in well, behavior is quite good as well."*): `MaxWalkers` 1200, `PerPlayer` 100 stand. To tune live: the shares and rages are Director
settings (`FightMurderJoin`, `TemperRageMin`, `MoodFurious` ...), so `[GtuoDirector set`.


### 11e. The trace, and Odelia's lead *(2026-10-19)*

*Captain, on the droplet: "i thought the 'lead the way' instruction was clear and she'd lead me where she
said she was going, but she went to the merchant's guild instead, and then followed me around. ... if
feasible improve logging so future such interactions do not require such journal commands to debug."*

**What happened** (the droplet's journal, 22:45-22:47 UTC). Odelia, walking to the Conservatory, answered
"lead the way, I'll attend" with `lead_to britain.bard_hall_1` (while *saying* "Pray do not follow") and set
off. **Every baked route from the inn's quarter to the Conservatory passes through the Merchants' Guild's place
node** (inside its building): Dijkstra took a place's node as a plain waypoint, and 241 of Britain's 2,162 routes
between places went through some shop. Asked again ("where is she" → `lead_to` the same place), the lead
was searched afresh from inside the guild and found no way out (the join failed; why, nothing recorded), so it
fell back to `follow`: her scene became "walking alongside Aldric", and the model chose `follow` for every line
after, "lead the way" included.

**Fixed:**
- **Routes don't pass through shops** (`Routes.PlaceTransitSteps`, 100 steps for passing another place's node).
  Measured on the baked network: at 30 or more none do, 147 routes grow (by 3 steps at the median, 23 at most),
  none become unreachable. Ordinary walkers' errands no longer cut through shops either.
- **A lead asked for again carries on** (same player, same place: no new search), and **a lead that can't
  start while one is under way keeps that one** instead of turning the guide into a follower.
  Self-test: `Distribution/GTUO/selftest-lead.txt`, with a bot online (passed locally, 16:35).
- **The TALK prompt** (`vocabulary.md`, `task-talk.md`): `follow` is "they lead and you keep them company",
  `lead_to` "you go first and show them the way", each with example phrasings; the action must agree with
  the words; people speak carelessly, read what they mean; "lead on" while leading means the same `lead_to`
  again. **The farewell intent is anchored** (it matched "see you" anywhere: "lead on, I'll see you there" ended
  the conversation and the lead).

**Measured, the prompt** (Qwen3.5-4B, Odelia's real card, 5 runs a line; `build-check/odelia/`): mid-lead
"lead the way" 8/10 → 10/10 `lead_to`, "let's go" 0/5 → 5/5; "follow me" and "walk with me" still `follow`
(9/10). The Captain's sloppy *"ok i'm down to com e with u letsgo"* (to her errand): 0/5 → **2/5**, the rest
`follow`; with a place just discussed ("I could show you the bank") "ok im down letsgo" and "sure, show me"
were 5/5 before and after. Two variants were tried and not adopted: the actions renamed `take_them_to` /
`go_with_them` (no better: "come with u" read as `go_with_them` 5/5), and the answer written **say first, action
after** (words and action then agree, refusals coming with `none`, but this proud persona refuses in character
most of the time: a design choice for the Captain).

**The trace** (`server/Trace.cs`). Every decision touching a player is a note: what was heard and why this one
heard it (named, already talking, nearest; or let go: busy, still speaking, too soon), router, model or fallback
answer with action and mood, an action dropped by validation and why, what came of it (leading, with the route's
length and any place passed; a failed lead with each node's reason; following; walking along), waiting for a
lagging player, arriving, stopping an escort and why, stopping for a player and walking on and why, the end of a
conversation and why, attacks, flight, memories kept and not, fights (each onlooker's run / watch / pile-in odds
and roll), tempers (rage from a mood, fight or run, standing down, yielding), muggings. Each note goes to the
shard's log (the frequent ones, stops, waits, fight choices, rage, only to the other two), to the townsperson's and
the player's trail (`[GtuoTrace`, last 80 each), and **down the voice link to the dev machine**, where the broker writes
`GTUO/llama/logs/<shard>-<date>.log` beside its own record of every model call whole (`.jsonl`: layer 4, the raw
answer, timings). So a droplet session is read back on the dev machine, with no SSH. The broker treats the notes as text like
any other (capped, escaped, rate-limited, only ever written to a file); an older broker drops them unread.
*(2026-10-23: the notes and the `.jsonl` carry players' words; kept for development and analysis, Ruling 41.)*

**Second session, read from the new logs** (local, 16:43-16:46; *Captain: "tried to get 2 NPCs to lead me to
despise dungeon, but they went a little nutty on me"*). Despise isn't one of the 51 places the grammar allows, so
both "led" to the nearest it could name (the Customs, `britain.docks_1`); Mirabel, who has no routes, walked along
instead and answered "stop following mirabel" with `give_quest`; and Carrick, a walker with no quest at all, said
"My pet is lost in Despise": **the grammar offered every action to everyone**, and once the model began
`give_quest` the grammar forced `lost_pet`, the only quest there is, and its words followed. **Fixed:** the server
sends each request the actions that townsperson can carry out (`Talkers.ActionsFor`: a shopkeeper never `follow`
or `lead_to`, only a Director's walker `lead_to`, quests only for a persona whose rules name one, the shove only
where allowed, a chat only `none`) and the broker cuts the grammar's act rule to them (`grammar_for`); the TALK
task says the way is known only to Britain's places (anywhere else: say so, `none`), that a lead with no place
agreed asks where, and that being sent off or told to stop following is `end`. **Replayed** with the session's own
requests (`build-check/odelia/replay.py`, 5 runs each), before → after: Mirabel's Despise line 0 → 5 (`none`,
"Despise is a dungeon full of monsters. I can't go there with you."), "stop following mirabel" 0 → 5 `end`,
Carrick's Despise offer 1 → 5 `none`, a walker told "stop following me" 0 → 5 `end`, "take me to the bank" 5 → 5;
Carrick's "lead the way" after it 0 → 1 (his history in the replay still holds the invented pet and the docks).

**Townsfolk are made in town only** (Captain, 2026-10-19: *"NPC spawns happening out of town as much as in
town ... the graveyard was full of NPCs"*). The Director counted a player in Britain anywhere in the route
network's rectangle and made walkers on any of its nodes, and a quarter of them (322 of 1,299: the graveyard and
the outskirts) lie outside ModernUO's Britain town region. Now only nodes inside that region are spawn points
(`SpawnRegion`, "Britain"; empty for anywhere): 976 of the 1,299, the fields included (they are part of the town).
Containment is tested on the town region itself, not on the region found at a point, which by the inn is the
practice arena's. Players are still counted across the whole rectangle, so one at the edge of town still sees its
street, made on the town's side; outside, the wilds' own spawns hold sway. Walkers may still walk out of town on
an errand (a healer's acolyte to the graveyard, now and then).

**On the droplet** 2026-10-20 01:11 UTC (GTUO `b8e2242`, at the Captain's word), and the droplet's broker on the dev machine
restarted with it: its log is `GTUO/llama/logs/droplet-<date>.log`.

### 11f. Room for the trailer's cast *(2026-10-20)*

Shooting the trailer (`stagecraft/`) on the local shard needed the town to leave the cast's lines alone, without
faking what it does. Three Director dials, all off while 0, as shipped (GTUO `e0107be`, `2792dca`, `Hush.cs`):
`HushNames` (players, by name), `HushTiles` (a townsperson that close to one of them says nothing, and nothing they
say is taken as talk: a passer-by had answered "Watch the blade.") and `ClearTiles` (a walker's step into that ring
around them is refused like a step into someone, so it waits, goes round or picks another errand; one already
inside isn't moved). What else the shoot learned about the town, and the dials each scene used, is in
`stagecraft/mordhuo-trailer/BOTPLAN.md` §0: the crowd is made around players, so marks need a lead-in; the town holds grudges against
a body that lingers after its player logs out; watchers walking out to a fight ignore the rings; a galloping horse
needs an empty lane; the mugger goes for whichever player the town picks; a riot is never certain.

**On the droplet** 2026-10-21 05:25 UTC (GTUO `2792dca`, with `dist` `e163d42`), the new dials at 0 there.

---

### 11g. Crowd tuning *(begun 2026-10-23)*

*Captain: "the crowd behavior is somewhat unpredictable ... a believable town, leaning toward the slightly
paranoid, medieval street justice mentality of a world like UO ... the general escalation curve of a GTA 1 to 5
star wanted level is a pretty solid analogy."* The plan is `tuning/PLAN.md`: what the code does now and why it
feels unpredictable, a wanted level from 0 (peace) to 5 (rampage) with bands to test against, sixteen scripted
bot tests, and the changes the dials can't make (the level itself, `RageFactor` split into peace and justice,
guards, the people's justice, unrest from the tax). Guards are now a walker type, called in by the level
(*"like GTA cops ... just slightly tougher than regular NPCs ... arrive more in force as crimes increase"*),
in place of §8.4's beefy patrols.

Settled the same day, before any test: **tuning first** (the dials there are, worked to their limit against
`tuning/SCENARIOS.md`, before new features or settings are proposed; ideas are tracked in the plan's §6 until
then); **NPCs keep MORDHUO's combat** (Ruling 42: the stray hits that spread a riot; it reverses the morning's
word for classic swings, which was never built); and the tuning's own records carry no words, with grudges
and any wanted level held in memory (Ruling 41; the existing logs stay). Found on the way: **390 of the local
pool's 492 people are dead**, and the dead never come back, so most walkers are now nameless templates with no
memories; the battery starts from a pool with everyone alive (`tuning/PLAN.md` §1.10, §6.9). The Captain's
answers to the scenarios' open points (`tuning/SCENARIOS.md` §6): a grudge lasts the townsperson's whole life,
walk to walk; mounted guards at level 5; night changes nothing; a high tax can turn the town on the throne's
holder unprovoked.

**Built 2026-10-23** (GTUO `3bdca78`; `tuning/PLAN.md` §6.9, §3):
- **Newcomers** (`server/People.cs`): with a type's people all dead or out, a newcomer is made in their place (a
  new name, the type's card). One who goes home with nothing to carry is forgotten; one with a memory or grudge
  stays in the pool. The dead are pruned (a newcomer entirely; one of the written people to the fact of death).
  On the first run: 62 newcomers within a minute of a player in town, 164 people alive (102 before).
- **Lasting grudges**, apart from the 16 memories (`MaxMemories` 16 since the same day): struck by a player,
  fighting one, or seeing one kill someone. For life; dropped at the player's death, online or not. Seen again
  (`TemperSeeTiles`, in sight), riled at once, their temper deciding: in the self-test a meek merchant knew the
  bot at once and ran. The model is told: "You hold a grudge against Aldric, who struck you (yesterday), and you
  have not forgiven it."
- **A killing in one blow is a murder** (found by the first tuning runs): Fights finds fights once a second and
  passed over the dead, so a townsperson killed outright before then drew no murder odds at all.
- **`CrowdLog`** (off as shipped) and the tuning runner (`tuning/run.py`, `analyze.py`; Stage.dll's `harm`,
  `brawl` and `kill` ops; the stage bots' `ifSeen`).

**First tuning pass, 2026-10-24** (`tuning/RESULTS.md`): `r2-lasting` chosen and set on the local shard for the
Captain's playtest (`RageFactor` 1 with the ambient dials divided to match, pile-on 0.004, riled townsfolk hitting
6-14 at skill 85, rage cooling at 0.12, `DensityFactor` 0.5). Also fixed: murder witnesses judged from where the
victim fell (GTUO `c2f3c89`). The droplet keeps its own dials until the Captain has played it.

**The wanted level, 2026-10-24** (GTUO `1ad50cc`, `server/Heat.cs`; `tuning/PLAN.md` §6.2): with r2 a punch drew
nearly as many as a murder (piling on knows nothing of the crime). A number per player, in memory: a blow 1 (a
weapon or a flurry 2), a murder 3, each further one more; a gray name at least 1, a red 3; a step down each
minute out of every townsperson's sight; 0 at death. It caps piling on, joining and stray recruitment at 2, 4, 8,
15 and none. Tested: a punch 2 on him every run, a murder 7-8, two murders 8-10, the street unchanged. Also: the
dead leave a fight (one kept open its 8 s was decided afresh once its player stood up). Local only, for the
Captain's playtest.

**A kindness noticed, 2026-10-24** (GTUO `0559089`, server `fb38f9241`'s `MordhuoMagic.BeneficialCast`; Captain: "a
spell cast on an NPC should be reacted to like other interesting events"): a player's beneficial spell on a
townsperson is remembered and answered as a deed done to them, "(Bruno casts Bless on you)", through the talk
pipeline: "Thank ye kindly for that good wish, Bruno; it makes me feel quite safe indeed." (calm, 582 ms).

**Dummies kept clear, 2026-10-24** (GTUO `a3f49e0`; Captain: "NPCs should be avoidant of the training dummys, they get in
the way too much"): a walker's step into `DummyClearTiles` (2.5) of a training dummy is refused like a step into
someone. By the arena, townsfolk within 2.5 tiles of a dummy fell from 1.43 a sample to 0.49, the street as busy.

### 11h. A player's first reports *(2026-10-23)*

From a player, a player on the droplet (MORDHUO.md 4.28 has the rest): *"fields have no affect on them
(paralyze field, fire field, poison field)"* and *"the npcs can sometimes walk through walls"*.

- **Paralysis** (GTUO `36afdac`): GTUO moves its townsfolk itself, and never asked whether they were
  paralyzed; UO's own AI does, and their swings already stopped. Walking, fleeing, going home, muggers,
  stepping away from a fight and easing aside for a rider now all hold a paralyzed or frozen townsperson.
  The fields' damage was the server's (UO keeps area spells and fields off innocents): fixed there, so a
  field on the townsfolk is harm to an innocent like a blow (*Captain: "NPCs should be vuln to all spells
  including paralysis"*).
- **Through walls, most likely through shut doors**: a walker blocked at a door tile on its baked way steps
  onto it (`Walkers.Walk`, `PassDoor`, the same in `Muggers`) without opening the door, so crowds never jam
  at doors (§11c: "an open door swings onto the next tile, so walkers pass doors"). The door opening
  (`OpenDoor`) is only reached when someone stands beyond. Seen from outside, a townsperson walks through a
  closed door. **Kept as it is** (Captain, 2026-10-23: "keep door stuff as-is, better to not clog doors").

### 11i. Lord Test's session *(2026-10-27)*

The Captain on the droplet as Test, 21:23-21:30 UTC: struck townsfolk, took Lord British's throne, set 90% then 0%,
argued with Neva and Kern, killed both. Read from the log; fixes (local, not yet on the droplet):

- **Stuck at the dummies** (Walkers.cs): 31 of the session's 42 stuck walkers were refused a step into the room kept
  around the four training dummies planted in the street's middle (`DummyClearTiles` 2.5 around x 1485, y 1603-1612,
  MORDHUO 4.36), a band about five tiles wide down the street. The stuck report blamed "the map ... allows it"; it now
  names the dummy's room (GTUO `7cd833a`). Then the room itself (Captain: "keep NPCs at least 2 tiles away from
  dummies, to prevent accidental hits. if one is jostled closer by a crowd, that can't be helped"): `DummyClearTiles`
  2, a step ending closer than that (and closer than before) refused, exactly 2 allowed, stepping out always (GTUO
  `2d0705a`); 90 s by the dummies with 80 townsfolk about, none stuck. The rest stuck at two vendors on route corners (Weaponsmith Janet at
  (1446, 1646), Architect Mae near (1429, 1598)), where the map refuses the baked step.
- **Townsfolk know their ruler** (Talkers.cs, Thrones.cs; `7cd833a`): every request already said who holds each throne
  ("the realm now", the system prompt's last layer); a throne-holder speaking is now also named as the ruler in the
  situation ("Test is Lord Test, who holds the throne of Britain and sets the tax: your ruler, and you know it"). Neva
  had threatened to report Test "to Lord Test". The Chronicle (G6) isn't built; this doesn't need it.
- **The Viceroy keeps tax lines** (`7cd833a`): "0%" set the rate and Kern answered it too; a line the Viceroy takes
  is no longer heard by townsfolk.
- **A yield holds** (Tempers.cs; `1b0994e`): a yield cleared rage and grudges, so the next tick dropped the
  calm-looking state and the 30 s sit-out with it; Kern yielded and fought by turns. Now kept to its end; for
  `YieldGraceSeconds` (4) blows are taken, the yield cried again (`YieldCryMs` 1500), and they still count against a
  player; struck after that, the townsperson defends itself and yields no more (Captain: "beyond that (a few seconds)
  getting hit again should provoke retaliation/self-defense"). Stage-tested: yield, 4 s of blows taken, then
  self-defense.
- **Not yet:** influence (§8.8, proposed); a memory credited to the player that was the townsperson's own words
  (Neva's "Test said he had never heard of me before"); Neva repeating a line.

### 11j. The Chronicle checked against the sessions *(2026-10-28)*

The Captain's session on the droplet as Test (16:19-16:26 UTC) and the day's local sessions, read from the brokers' logs
and set against `chronicle.json` and `people.json` on each shard. The Chronicle told what happened; what townsfolk kept
of it didn't always agree. Fixed (on the droplet 2026-10-28 19:23 UTC, with 11k):

- **One verdict per death** (`server/Deaths.cs`). The fight, the wanted level, the witnesses' grudges and the Chronicle
  each judged a townsperson's death for themselves, and disagreed. A fight looked only at its **first** murder, so
  Allard and Missy, murdered later in the same brawl, were printed as murders but left nobody holding it against Test
  (11 of the story's 12 witnesses held no grudge; locally 38 of 67). Hailey, gray from attacking Christoph, was a murder
  to the street (the onlookers chose again with a killing's odds) and a killing to the paper. Ain was killed by Test to
  the fight and by Jal to the paper. A self-defence kill raised the wanted level as a murder (eight such on the droplet
  would have made Test red). Now each death is judged once: the killer is the last blow's (a beast's, its master's when
  its own), murder is a player's killing of a townsperson who wasn't gray, a mugger, or the one who started the quarrel,
  and its **witnesses**, the pool's people who see the body within `WitnessTiles`, are the paper's witnesses, those who
  remember the dead by name and, for a murder, those who hold it against the murderer. Every death in a fight is
  answered; the first murder still sets the onlookers to choose again. Trace: "murdered by Bruno in the street (2 saw
  it)", "killed by Bruno: self-defence, no murder", "killed by Jal: not by a player, no murder".
- **A player's death ends their quarrels**, as it ends grudges and regard: one who swung at them before they died,
  killed by them after, is no self-defence (the `brawl` take: Brazil).
- **Onlookers are told who struck first** (Fight.Starter, from the quarrels), or that they didn't see it. Asked to talk
  of who started it with nothing to go on, they made it up: Gareth's "Hailey struck first, poor soul" of a woman Test had
  struck as she watched.
- **Hearsay keeps names capitalised**: every headline's first letter was lowered ("test took the throne", "lord
  Bruno"), and Paloma said "lord Test". Only "A", "An", "The" and "That" are lowered now.
- **A chat line answered after its chat had ended** (one walked off, trouble came near) was taken for a conversation
  with a player, "no one", and kept in the talker's history, which the next player to speak to them inherited (Connor
  answering Nevin about bread). Now it is said and no more: trace "(the chat over)".
- **Newcomers don't take a name the Chronicle still carries**: Trent, Beauregard and Mahala were walking about locally
  while the paper said they had been killed.
- **The editor**: one player fallen again and again is "Bruno was struck down twice", not "Bruno were struck down"; a
  ruler's death is filed under the bare name, so "Lord Bruno" and "Bruno" are no longer two men in a story.
- **A mugger who found nothing** "got away empty-handed", not "escaped with the loot of".

Tested with the stage (`tuning/playtest.py`): a new `brawl` take (a townsperson set on the lord and killed, then three
one-blow murders in the same fight): every murder seen held by its witnesses, the paper's witnesses the same people;
`defence`, `news` and `editor` as before. **Left as it is:** the 4B model now and then ignores the realm line (a chat at
08:47 locally agreed the tax "bites hard" at 0%); a murder nobody saw is still not entered, and leaves no grudge.

### 11k. Tax talk, why townsfolk attack, and the town's evaluation suite *(2026-10-28)*

*Captain: "for tax talk, maybe wrapping the tax rate data sent to llm with context explaining how they should feel about
it ... after this continue with automated scenario testing and evaluation of expected outcomes across in-game NPC
reactions, chronicle, NPC memories and propagation, later NPC re-encounters. logs should include reasons for NPC
decisions to attack if they aren't already."*

- **The tax as a feeling** (`Influence.TaxFeeling`): every talk and every chat now carries one line on how the trade tax
  sits with that person, by their stake in it (`TaxStake` x rate): "There is no tax on trade at all now: 0%, none. You have
  nothing to complain of in the tax, and you are glad of it." / "...hardly touches your living" / "...is a nuisance to
  you, no more" / "...weighs on your living, and you grumble about it" / "...is ruining your living, and you resent it
  bitterly"; to the ruler's face, "the 90% tax Bruno has set...". The realm line says none as none ("takes no tax at all on
  trade"). Replayed through the model (8 runs each, `build-check/tax/`): Palmer answering "Test's tax is eating my profits"
  at 0% complained 2/8 before, 0/8 after ("Test takes no cut at all, Manfred. You keep your gold and sell freely");
  asked about the tax at 0%, 4/8 before, 0/8 after; at 90% a merchant complains every time, a low-stake smith mostly says
  it touches him little. In the stage take: "I am glad to hear the tax is zero" at 0%, "Ninety percent? That is a robbery,
  my lord!" at 90%.
- **Why they attack, in the trace** (Tempers.cs): every rage and threat now keeps its cause, and a townsperson who swings
  or runs riled says why: "Kaspar: fights Bruno (rage 19.0 of 10.0, nerve 0.09, fists): against Bruno: set on it by the
  stage; riled by set on it by the stage (Bruno) 15.0, struck back by Bruno, whom it went for 4.0". Causes: struck,
  struck back, struck after yielding, a stray from someone else's fight, blamed for a blow unseen, saw someone strike
  another, the model's mood at words, jostled, piled into the fight or joined the crowd, a crime seen, a monster, known
  again (and the grudge's deed), the lord's word defied. "Turns to" names its cause, and "attacked by" a townsperson says
  whether it meant the blow or it was a stray from its own fight.
- **The evaluation suite** (`tuning/evaluate.py`): six stage takes with the bot Bruno, each followed by checks of what
  should have come of it in the trace, the model requests, `people.json`, `chronicle.json` and the stage's answers. Hard
  checks are code and fail the run; soft ones are what the model said. Stage hooks (`server/StageHooks.cs`, called only by
  the local Stage.dll's new `gtuo` op): save the town now, clear the street, bring out a witness, one who only heard, one
  with nothing against him or a newcomer, and a player's wanted state.

  | Take | Checks |
  |---|---|
  | `murder_seen` | the verdict and its count of witnesses; the paper's murder; as many holding it as saw it, all of them the paper's witnesses, each at regard -40 or below and remembering the dead; Bruno red |
  | `self_defence` | an attacker killed by Bruno: self-defence in the trace, a killing in the paper (or, unseen, nothing), no murder grudge, no murder on the wanted level; the attacker's fight says why |
  | `propagation` | a fast day: the news reaches people who weren't there (106 in the run), no witness reads it as news, everyone who heard thinks less of Bruno, and the first hearing comes an edition after |
  | `reencounter` | Bruno away at the east bank: a witness brought to him knows him and fights or runs, saying why; one who only heard isn't riled and is told it as hearsay; a newcomer is spoken to |
  | `death_cleanses` | murder, then Bruno dies and is raised: no wanted level, no grudge-holder, no witness left, none saved |
  | `tax` | a merchant at 0% and 90%, a beggar at 90%: what each is told and how they answer |
  | every take | every fight and riled-but-runs note gives a cause; nobody is told hearsay or a grudge they don't have |

- **Found by the suite, and fixed:**
  - **The wanted level outlived a death** when the player was raised within the second: only a once-a-second poll cleared
    it, and only if it caught them dead. Now the death event clears it (`Heat.HeatDied`).
  - **A new life's murders cost nothing with those who read of them.** The editor folded them into the story of the
    player's previous life, and hearing a story weighs only deeds after the player's last death, judged by the story's
    start. A story now never runs across its culprit's death.
  - **A townsperson called Will couldn't be spoken to by name**, nor Robin, Holly or any name that is also a word (kept
    from matching so "I will go" doesn't summon Will): "Will, what news?" went to whoever stood nearest. Such a name now
    counts when it is plainly said to them, first before a comma or a cry or last after a comma.

### 11l. The lag chase, the Chronicle climates, and the first unit of politics *(2026-10-29/30)*

*Captain: "focus now is your high density lag experiments, and then general NPC behavioral observation".* The record is
`tuning/OBSERVE.md`; in short:

- **NPC deaths cost the server nothing worth the name** at densities 0.5 to 3 (`tuning/lagchase.py`: murders, a riot,
  ten deaths in a second; the loop never paused past 62 ms on a dev-machine core with the model off). The droplet's "lag when
  NPCs die" is the client's or the network's. On the dev machine the local shard stalls 200-400 ms while the model generates, by
  some wait not yet named (not CPU, priority or paging). At density 3 and over, the cost is A* joins in a riot.
- **The Chronicle climates** (`tuning/observe.py`; stage hooks `Chronicle`, `ChronicleClear`, `Survey`): a town told of a
  tyrant, a good lord, a lawless street, a mixed record. Talk followed the climate closely and regard exactly as written;
  conduct only one way (a town that liked its lord stayed out of fights against him, one that despised him fought him
  no more readily than any other), the lord's word was almost never heard past 4 tiles, and the raised lord was dead to
  those who had seen him fall.

**Ruled and built** (2026-10-30, local): regard sways who joins a fight against a player (`RegardJoinFactor`: the odds
times 1 - regard/100), the first unit of the politics to come (TODO 69, "Politics"); the ruler's command to stand down
carries like a shout (18 tiles, named or the nearest riled; the command list stays fixed, the model doesn't read it); a
player seen to fall and raised is known as raised, the death remembered; a townsperson sent home mid-fight is no longer
judged dead (298 false deaths in the droplet's log of 10-28); `ChatEnabled` gone; and **the town held at 1,000 living
people** (`PeopleMax`): every newcomer who heard the news was kept, and the dead stay dead, so the pool grew without end;
now a newcomer who carries something takes the place of one at home who carries less. Crime under a lord's rule
doesn't touch his regard: to be revisited with the politics.

**From the Captain's session as Test** (2026-10-30, `tuning/OBSERVE.md` 3.5-3.6): 38 townsfolk fought him, none for
the mugger's cut he had just set: grudges from 10-28, and every onlooker's odds raised by a two-day-old story of his
murders (-30 regard, heard by 225 of 255). Built: **bystanders keep clear of every fighter** (`FightClearTiles` 4,
running inside 3), and those who wander back while it lasts keep clear again, after Poloma, a watcher, was killed by a
blow meant for an attacker (bystanders in reach in a moving fight: 21 in three runs to 1); and **the talk answer's mood
names its target**, speech first and the mood after it, toward the speaker by name or toward others, only the first
riling them at the speaker, after Shela, furious at his attackers, was set on Test (insults 6 of 6 right, pleas 3 of 6).
**The model deciding who fights** was measured and set aside (Captain: "LLM-powered NPC decisions won't scale to many
players at once so let's leave that"): the voice server answers about 3 decisions a second beside the chats, 25
onlookers re-deciding every 10 s wait 4.4 s at the median, 50 fall behind without limit, and the 4B model chose "fight"
15 times in 17.

### 11m. A ceiling for crowds *(2026-11-05)*

Scaling tests with stage bots (the project's `stagecraft/scaling/SCALING.md`): players each riling a mob of their own
and kiting it into the bank street. With mobs, the town's own size and its chases set the ceiling, not the player
count: at 32 players (~1,850 townsfolk, ~640 chasing) one dev-machine core was saturated, the loop stalling up to 1.3 s,
and the players rubberbanded. Riled townsfolk run their AI on its fast clock, swing, and search for paths, a third of
the searches failing in the crush.

**Ruled and built** (*Captain: "set it to 400-500 locally and we'll keep droplet in sync ... make it so"*), each a dial in
the `[Gtuo` panel:
- **The town's size** is capped: `TownCap` 450 townsfolk out at once, whatever `DensityFactor` x `MaxWalkers` allows.
  With many players online each one's street thins.
- **Townsfolk fighting at once** are capped town-wide: `MaxFighting` 250. Past it, one that would join a fight holds
  back (`FightHoldMs`, 3 s) and asks again; one struck by its target still defends itself.
- **Pursuits are shorter** (*Captain: "pursuers pursue quite far from the player, I believe even from offscreen they keep
  coming if you give them a moment to catch up"*): `PursueTiles` 12 to 9 (a fighter keeps its target to 15 tiles, inside
  the screen), `FightPerceptionTiles` 20 to 14, and a grudge's target out of sight is let go after
  `GrudgeUnseenSeconds` 2 + `GrudgeUnseenFocusSeconds` 4 x focus (was a fixed 3 + 10 x focus, up to 13 s).
- **The wanted level's top caps** come down: `HeatCap4` 15 to 12, `HeatCap5` from none to 20.
- **Route joins are rationed**: after a failed one a walker waits `JoinBackoffMs` (1 s), doubling to `JoinBackoffMaxMs`
  (8 s), and the town makes at most `JoinBudgetPerSecond` (80); an escort a player asked for is never rationed. A blocked
  walker retries after up to `BlockedBackoffSteps` (3) step-times.

Measured at 32 players chasing into the bank: the server from 77% of a core (peaks 200%) to 27% (peaks 41%), late ticks
in the chase 1,993 to 35, the worst stall 1.1 s to 92 ms, GTUO's own cost 319 to 35 ms a second. The crowd is smaller
for it: a town of 450, and mobs of about 10 a player.

## 12. Open questions

None for the Captain at present. Agreed 2026-10-23, to build (`tuning/PLAN.md` §6.9): template walkers become
new people who can remember, and grudges a class of their own, kept for life; the pool's size is tuned to make
meeting the same person twice on one ride across Britain very unlikely (`tuning/SCENARIOS.md` S15). The crowd tuning's own open
points are in `tuning/SCENARIOS.md` §6. Every other question raised so far is settled in §2.

Values marked *proposed* (the evasion countdown, the fillers' timings, the return horizon) are set
in play. Engineering questions sit with their phase: G3 decides how transient townsfolk are kept
out of the world save (§3a).

## 13. Politics *(a draft for review, 2026-10-30; TODO 69)*

*Captain, 2026-10-30: "a believable political conflict with throne-taking, tax, in-game events and player choices
determining the ebb and flow of war", toward "a political state in which neither side is necessarily in charge, but
rather, the NPCs are, resulting from overthrows/revolt upon the experience of intolerable extremes".* Nothing here is
built (Captain: "doc only, no building").

**The principle that governs the rest** *(Captain)*: "trying to simulate an entire society with a 2-throne system needs
to behave in ways that serve the players to create fun, not accurately simulate an entire city embroiled in political
upheaval." And: "I still strongly fear our whole system is too complicated so we'll need to review entire plan more."
Every piece below is to be judged by whether a player feels it and enjoys it, and cut if not.

### 13.1 Rulings so far *(Captain, 2026-10-30)*

- **No march.** A town turned against its ruler doesn't march on the castle as an event: the ruler is set upon where
  the town meets him, by the machinery it already has.
- **A ruler's death loses the throne, whatever kills him** (a duel, a monster, the town), and its rate goes back to
  0%. (Today a holder keeps the throne through death, until someone takes the room.)
- **Both thrones work alike: a rate the ruler sets, that pays him and harms the people.** Lord British's stays the tax on
  vendor trade. Lord Blackthorn's becomes a **crime quota**: the higher it is, the more muggers are about, in step with
  it, and none at 0%. "Increasing % on each benefits the ruler and harms the people, thus threatening the ruler through
  unrest increase."
- **The quota is also the ruler's share of every mugging's haul**, one number for both, at most **90%**: at 100% a
  mugger would keep nothing and have no reason to rob.
- **Standing starts neutral.** A townsperson with no stake and no experience of a ruler holds no opinion of him, unless
  the Chronicle gave them one. Standing is the mean over everyone, the neutral counting as neutral.
- **Players' deeds move the two thrones oppositely.** Players doing bad things in town lower the standing of
  Britain's ruler and raise Blackthorn's; good things the reverse. (This takes the place of the earlier "crime under a
  lord's rule doesn't touch his regard": it touches the throne's standing, by its side.)
- **A ruler can become despised while offline.**
- **No fixed timings.** The stages take as long as the townsfolk's experience makes them take, tuned afterwards.

### 13.2 The core

**Two rates, one shape.**

| Throne | The rate | It pays the ruler | It harms the people |
|---|---|---|---|
| British | tax on vendor trade, 0-100% | the tax, to his bank (as now) | dearer trade, felt by each by their trade (`TaxStake`, as now) |
| Blackthorn | crime quota, 0-90% | that share of every mugging's haul | muggers in step with the quota: none at 0%, oftenest at 90% |

**Standing.** For each throne with a holder: the mean, over Britain's living people (the whole pool), of what each
thinks of its holder. Into it go:
- each one's grievance at the rate, by their stake (as the tax is felt now: `TaxFeeling`, `RegardOf`);
- what the Chronicle has told them of him (as now);
- players' deeds in town, for or against the throne by its side: bad deeds against Britain's, for Blackthorn's; good
  deeds the reverse;
- everyone else at neutral.

**Stages**, by standing (entering a stage asks more than staying in it; no fixed durations):

| Stage | What the town does | What players see |
|---|---|---|
| Content | nothing new | nothing new |
| Restless | grumbling about the ruler in chats; his word defied more | the criers and the paper report discontent |
| Despised | every townsperson who sees him treats him as a murderer: the wanted level's mob, piling on, grudges | a headline; the street turns on him wherever he goes |

**Losing it.** Despised, the ruler is fought on sight; at his death (or any death) the throne is empty and its rate 0%,
and the Chronicle says so. Whoever takes the room next starts from what the town thinks of them. The empty throne is the
people's: nobody rules, nobody squeezes.

### 13.3 The balancing loop the Captain named, deferred

*Captain: "ultimately this should be balanced by guard activity which requires higher taxes to improve. this reveals
the delicate balancing act that has no real reference for how to do it right: more brit tax > better guards >
muggings dealt with better > npc's pleased about crime but also annoyed about high tax."*

So the two rates would meet: Blackthorn's quota sends muggers out; Britain's tax pays for the guards who deal with them.
A town under a high quota and a low tax suffers the muggers; under a high tax it is safer but poorer. Not in the core:
it needs guards (`tuning/PLAN.md` §6) and a way for townsfolk to feel safety, and it is exactly the kind of coupled
system the principle above warns about. It belongs to the review.

### 13.4 Deferred, each a layer once the core works

- **Order and Chaos**: a lean per townsperson, guild fealty at the guildstone, side-taking in PvP by alignment. The two
  thrones are already its two sides, and the deeds rule above already gives them opposite interests.
- **Townsfolk standing with a player** in a fight, and so recruiting them to take or hold a throne.
- **A council**: the people's throne with a will of its own, in place of the plain empty throne.
- **The model's judgement of stance** (`tuning/OBSERVE.md` 3.6).

### 13.5 For the review: where the complexity is

What makes this hard to reason about is the number of things that move standing and the couplings between them. Listed,
so the review can cut:

1. Four inputs to standing: grievance at the rate, the Chronicle, players' deeds by side, and the neutral majority.
2. Two rates with different victims (the tax by trade, the quota on everyone) and, later, a third coupling (guards
   paid by the tax).
3. Standing per throne *and* regard per townsperson per player: two scales that must agree.
4. Three stages with hysteresis and no fixed timings: the thresholds only tuning can find.
5. The ruler's death resetting everything.

**One candidate simplification, for the review only.** A single **town balance** from Order to Chaos, in place of a
standing per throne. Bad deeds and Blackthorn's quota push it toward Chaos; good deeds and Britain's tax push it toward
Order; it drifts back to the middle with nothing pushing. At the Chaos end the town turns on Britain's ruler; at the Order
end, on Blackthorn's. The mugging rate and, later, the guards read the balance directly. One number for the whole town,
which a player can see in the paper and the street, and which each ruler moves in the direction that pays him and
threatens him. Per-person regard stays what it is now: how townsfolk treat individual players, not politics.

### 13.6 Measuring before building

The climate takes (`tuning/observe.py`) and the `Survey` hook already give a standing of sorts: the tyrant climate
-59 among those out, the good lord +32. Adding the pool-wide figure to `Survey`, and running the tax-shock and
long-absence scripts (`tuning/OBSERVE.md` §4), would show how fast it moves before any threshold is chosen.
