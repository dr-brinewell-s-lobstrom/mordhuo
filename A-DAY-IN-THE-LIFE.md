# A Day in the Life of NPC Tamsin, Smith's Apprentice

*How a GTUO townsperson is written, born, lives, remembers, fights, gossips and dies, told by example.*

Sources: GTUO.md (rulings, design, and the "as built" notes through §11m), MORDHUO.md 4.3d, 4.5, 4.21 and 4.25,
`GTUO/config/townsfolk.json`, `GTUO/config/people/britain.json`, a live `people.json` record, and `tuning/PLAN.md`.
NPC Tamsin and her story are invented. Every mechanism she meets is real and running unless it is marked *not yet built*.

---

## How to read this

Each step of her life ends with a short note on **who decides** and **where the result is kept**:

```text
+------------+-----------------------------------------------------------------------------------------------+
| Tag        | Meaning                                                                                       |
+============+===============================================================================================+
| [Director] | Deterministic server code in GTUO.dll, on the shard, every tick. Strictly, "the Director" is  |
|            | the part that fills the streets. Here the tag covers all of GTUO's server code (crowd,        |
|            | tempers, fights, deaths, Chronicle), because none of it is AI                                 |
+------------+-----------------------------------------------------------------------------------------------+
| [Live      | Qwen3.5-4B on the dev machine's 3070 Ti, reached through the voice broker and answering in    |
| model]     | well under a second. Text in; text plus one validated action out. It has no tools             |
+------------+-----------------------------------------------------------------------------------------------+
| [Pregen    | The same kind of model, run offline in batches before she ever walks                          |
| model]     |                                                                                               |
+------------+-----------------------------------------------------------------------------------------------+
| Data →     | Where the result is kept                                                                      |
+------------+-----------------------------------------------------------------------------------------------+
```

**The rule behind everything: code decides, the model talks.** The model chooses NPC Tamsin's words, and it judges how
words make her feel (one `mood:` line). Code decides everything she *does*: where she walks, whether she fights, whom
she fights, what she remembers, what she hears. Letting the model decide who fights was measured and set aside:
it doesn't scale, and it chose "fight" 15 times in 17.

---

## The cast

```text
+------------+----------------------------------------------------+------------------------------------------+
| Who        | What                                               | Why they're here                         |
+============+====================================================+==========================================+
| NPC Tamsin | Smith's apprentice. Type smith_apprentice:         | Our protagonist: bold enough to see a    |
|            | reaction hold, tax stake 0.7, wealth 50, carries a | fight from the inside                    |
|            | Mace, Hammer Pick or Club. Temperament "blunt,     |                                          |
|            | hot, loyal". Curiosity 3                           |                                          |
+------------+----------------------------------------------------+------------------------------------------+
| NPC Orrin  | Merchant. Reaction meek, tax stake 1.0, wealth 150 | The contrast: the same events, the other |
|            |                                                    | way round                                |
+------------+----------------------------------------------------+------------------------------------------+
| NPC        | A staff-placed quest-giver who has lost her cat,   | The one kind of townsperson who comes    |
| Mirabel    | Sniffles                                           | back from death                          |
+------------+----------------------------------------------------+------------------------------------------+
| Player     | A peaceable player                                 | Talks, asks the way, gets mugged, and    |
| Rook       |                                                    | tramples her once on his way out         |
+------------+----------------------------------------------------+------------------------------------------+
| Player Vex | A troublesome player who will become Lord Vex      | Insults, taxes, murder, apologies        |
+------------+----------------------------------------------------+------------------------------------------+
| NPC Bram   | A dockhand                                         | The first townsperson Player Vex strikes |
+------------+----------------------------------------------------+------------------------------------------+
| A cutpurse | Type cutpurse                                      | Crime by townsfolk                       |
+------------+----------------------------------------------------+------------------------------------------+
```

---

## Part 0: Written, before she is born

NPC Tamsin exists as data long before she has a body. There are three layers, made in three ways.

**1. Her type, written by hand** (`config/townsfolk.json`). Every smith's apprentice shares it: the reaction (*hold*:
mostly fights rather than runs), the trades her errands go to (smithy, provisioner, tavern, miners' hall, with
weights), her outfit rules (shirt or doublet, dyed or neutral), the weapons she might carry, her stake in the tax (0.7),
and her wealth (50, which sets how much a gift of gold means to her).

**2. Her self, written by the model** (`corpus/pregen.py` → `config/people/britain.json`). Code picks the skeleton
from a fixed seed: her type, her sex, a name from ModernUO's lists (never used twice), and one life detail from a list
of fifty, so no two apprentices come out alike. The model fills in the rest under a JSON schema:

```json
{
  "id": "smith_apprentice.07", "name": "Tamsin", "female": true, "age": "young",
  "card": "Tamsin, apprentice at the Strength and Steel, three years at the anvil. Blunt, quick to anger, quicker to laugh. Speaks plainly.",
  "home": "a loft above the smithy", "family": "a brother on the fishing boats",
  "temperament": "blunt, hot, loyal, sooty", "speech": "short words, no flourishes",
  "opinions": ["A blade's only as good as the hand that quenched it.", "..."],
  "gossip":   ["The miners say the north shaft is cursed.", "...", "..."],
  "greet": ["Mornin'."], "farewell": ["Off with you, then."], "name_line": "Tamsin. I work the forge.",
  "fillers": ["Eh?", "Hold on..."], "attacked": ["Oi! Back off!", "You'll regret that!"],
  "curiosity": 3,
  "ruler_gossip": "...", "sanctum_gossip": "..."
}
```

A deterministic validator throws out modern words, out-of-era names, references to the game's internals, and
near-copies of other people. It mends the model's habits rather than discarding the work ("God" becomes the Virtues,
shillings become gold). About 500 people are written this way, across 17 types.

**3. Her nature, derived by code.** From her type and the words of her temperament ("hot"), the server fixes three
numbers for life:

- **Temper**: how much rage she holds before she swings. Twitchy is 2.5, stoic is 10. NPC Tamsin is near the twitchy end.
- **Nerve**: once riled, whether she fights or runs. *Hold* types mostly fight; *meek* types mostly run.
- **Focus**: how long a grudge in the moment holds her, and how readily a bigger threat pulls her away.

**Curiosity** (1–5, from the model) decides how much of the town's news she takes in.

> **Who decides:** [Pregen model] writes who she is. Code picks the skeleton, validates, and derives the numbers.
> **Data →** `britain.json` (shipped, never changes) + `townsfolk.json` (her type).

---

## How she exists: a record and a body

This is the key idea. NPC Tamsin is two things:

- **A record**, kept on disk in `people.json` for as long as she lives. It holds her memories, her lasting grudges, what
  she thinks of each player she has met, the names of the dead she has seen, and whether she herself is dead.
- **A body**, which exists only when a player is nearby to see it.

```
   the people pool (about 1,000 records on disk)
          │  a player is in Britain; the Director wants someone of her type
          │  who is neither out already nor dead
          ▼
   CATCH-UP: she takes in the news she "heard" while away
          ▼
   a BODY is made 19–30 tiles from the player, out of everyone's view, already mid-errand
          │  walks, talks, witnesses, fights; the record is updated as things happen
          ▼
   no player within 30 tiles for 45 s  ──►  "goes home": body deleted, record saved
          │
          │  nothing runs at all while she's home, but the news keeps "arriving"
          └──────────────────────────────────────────►  (picked again later)
```

So her "day" is not continuous. **It is a string of walks**, each lasting minutes, separated by hours or days of
suspension. During suspension nothing is simulated: she doesn't eat, sleep or walk. One thing is accounted for,
because players would notice its absence: **gossip**. When she next steps out, the code works out which news she
would have picked up while away, as if she had been about town all along.

What carries from walk to walk: memories (the newest 16, important ones kept longest), lasting grudges, **regard** for
each player she has met, the last 10 corpses she saw, and her death. What does not carry: her position, her errand,
her current rage, her weapon drawn or sheathed, and the last few lines of a conversation. Each walk begins somewhere new.

Some details of the edges:

- **Unseen is not the same as gone.** UO shows 18 tiles. Beyond that, out of sight, she keeps walking for real as long
  as a player is within 30 tiles. Step round a corner and back, and she is further along her way. Only after 45 s with
  nobody within 30 tiles does she go home.
- **Idle players and ghosts count as nobody.** A player who hasn't moved off their tile in 5 minutes (a macroer, say),
  or a ghost, draws no townsfolk, and the ones near them drift home. Using skills, speaking or turning on the spot don't
  count as moving.
- **Her body is never in the world save.** It is a stock ModernUO `Actor` dressed by GTUO. A shard without GTUO loads the
  world without a trace of her.
- **The town has limits.** At most 450 townsfolk are out at once (`TownCap`), up to 100 drawn around each player, made
  at no more than 10 a second. With many players online, each player's street gets thinner.

> **Who decides:** [Director], all of it. *Not yet built:* the design's four "rings", in which an unseen walker's
> position would be computed from a clock instead of simulated. The 45-second grace is the simpler version that ships.

---

## Walk 1: An ordinary morning

### 1.1 Born mid-errand

Player Rook rides into Britain. The Director counts how many people are around him, finds a shortfall, and picks a route node
inside the town region, 19–30 tiles from Player Rook and outside every player's view. It wants a smith's apprentice, and
finds NPC Tamsin in the pool: alive, and not already out.

Before her body appears, she **catches up on the news**: every Chronicle edition since her last walk gives her a chance
at each entry (see *Between walks*). Then she is dressed from her type's outfit rules. She is one of the half who carry
a weapon (a mace, kept in her pack), but not one of the tenth who wear armour. Her strength is raised to suit what she
carries.

She is given an **errand**: a place of her trade, with places near Player Rook likelier, so that his street fills up. The
errand is the provisioner's. Her **route** is a Dijkstra search over Britain's pre-baked network (1,299 nodes, every step
checked in advance against ModernUO's movement rules), and then she simply follows the stored steps. No pathfinding runs
while she walks.

> **Who decides:** [Director]. **Data →** body in the world; "out" flag in the pool. No model call.

### 1.2 The walk

She walks a tile every 380–520 ms. MORDHUO's smooth-NPC glide draws her stepping as a fluid line at any angle; under
the hood she still moves tile by tile. She doesn't open shut doors. She steps through them, because crowds jammed at
doors were worse than the occasional townsperson seen walking through one, and the Captain kept it that way.

When something blocks her way:

- **Another townsperson** gets a gentle **nudge** aside (never a shopkeeper, never someone talking), and then steps back
  onto its own way.
- **A tight jam** makes her wait, then go round with a short A* search back onto her route. Those searches are rationed
  town-wide, and she backs off after a failure.
- **The training dummies**: she keeps at least 2 tiles from them, so a practice swing doesn't catch her.

At the provisioner's she stops 6–40 s, then picks another errand.

> **Who decides:** [Director]. Walker tick every 25 ms.

### 1.3 A player comes near

Player Rook dismounts and walks toward her. Within 3 tiles **she stops and turns to face him**, giving him a chance to speak.
Talk range is short (2 tiles), and a walker that kept walking would never be spoken to.

She doesn't stop for a player who is plainly talking with someone else, who is in war mode (she takes no interest in
someone hacking at a dummy), or who only stepped into range in the last second (passing through). Nor does she stop
if three others are already stopped for him. If he moves past 4 tiles, or 12 s pass, she walks on and ignores him for
30 s.

Off their errands, townsfolk now and then **say why**: "Mind yourself." when shoved, "Well, that's over." after a
fight. These remarks are rationed to one in the town every 1.5 s, so they read as a street rather than a chorus.

> **Who decides:** [Director]. Lines come from pools written at pregen.

### 1.4 Spoken to: the quick answers

Player Rook: *"Where are you headed?"*

A line goes to whoever is **named** in it ("Tamsin, where...?", which even works for townsfolk named Will or Robin),
else to whoever is already talking with that player, else to the nearest. Everyone else carries on.

Most questions never reach the model. The **router** matches the line against a short list of intents and answers at
once from her own state, in her own words:

```text
+------------------------------------------+--------------------+-----------------------------+
| Player Rook asks                         | Answered from      | NPC Tamsin says             |
+==========================================+====================+=============================+
| Hello / thanks / farewell                | Her pregen pools   | "Mornin'."                  |
+------------------------------------------+--------------------+-----------------------------+
| Who are you?                             | Her name line      | "Tamsin. I work the forge." |
+------------------------------------------+--------------------+-----------------------------+
| What are you doing? Where are you going? | Her current errand | "Off to the provisioner's." |
+------------------------------------------+--------------------+-----------------------------+
| Where is the bank?                       | The place graph    | "East, past the fountain."  |
+------------------------------------------+--------------------+-----------------------------+
```

These answers involve no model call and no delay. A smith's apprentice and a noble answer the same intent in their
own voices.

> **Who decides:** [Director] (the router). Every question it *can't* answer is logged, so the intent list grows from
> what players actually ask.

### 1.5 Spoken to: the live model

Player Rook: *"Is the smithy taking on hands? I'd learn the trade."* No intent matches, so the line goes to the model:

```
 Player Rook speaks ─► shard ─► router?  ── match ──► instant answer (1.4)
                           │ no match
                           ▼
   the shard builds the request's "moment": her card, her errand, what she can
   see (Player Rook unarmed, blue, on foot), the realm (who holds the thrones, at what
   tax), how the tax sits with her, her memories as facts, any grudge, any news
   she has heard, and the last few turns
                           │  down the link the dev machine itself opened (outbound SSH)
                           ▼
   broker ─► llama-server, Qwen3.5-4B ─ output held by a grammar to the actions
                                         SHE is allowed (an apprentice can't give quests)
                           │  streamed back clause by clause
                           ▼
   action: none
   say: Master Gorman takes no one before spring. Bring your own ore and he might hear you out.
   mood: calm
                           │
   the shard checks the action against what she can really do, filters the
   words (era, length, nothing out of character), and speaks them clause by clause
                           │
   a second small request: "anything worth remembering?"  → one line, or "nothing"
```

- **Fillers.** If no words have come after 1.5 s she says one of her own fillers ("Eh?"), again at 4 s, and at 6 s she
  gives up with "Sorry, my mind's elsewhere." In practice answers start in 0.2–0.5 s, so fillers are rare.
- **The prompt is layered** (world, vocabulary, task, then the moment), with the stable layers first, so the server
  reuses the cached opening and processes only the new turn.
- **The action line** is one of `none`, `lead_to <place>`, `follow`, `give_quest`, `advance_quest`, `accept_item`,
  `give_item`, `call_guards`, `flee`, `shove_and_leave` or `end`. The grammar offers only the actions this person can
  carry out, and the server validates whatever comes back. An invalid action is dropped and the line is spoken as `none`.
- **The mood line** is the one place the model's judgement changes her state (next section).
- **Memory is code's job, with the model's help.** A second, tiny request asks whether anything was worth remembering.
  Small talk gives "nothing". "I ate your cat" gives "Aldric said he ate Sniffles." Greetings and her own words are never
  kept, and a near-repeat replaces the older copy.
- **The conversation ends** when Player Rook walks off past 4 tiles, says farewell, or is silent for 30 s. Then she resumes her
  errand.
- **If the dev machine is off**, she answers from her pools and the router. Nothing in the game ever says "the AI is
  offline".

> **Who decides:** words: [Live model]. Action: [Live model] proposes, [Director] disposes. Memory: [Director], with a
> one-line [Live model] summary. **Data →** conversation turns held on the shard; a kept memory goes into `people.json`.

### 1.6 Kinds of conversation, and what each does to her

```text
+------------------------+------------------------+----------------------------------------------------------+
| What's said to her     | Who answers            | What changes in her                                      |
+========================+========================+==========================================================+
| Greetings, name,       | Router                 | Nothing                                                  |
| errand, directions     |                        |                                                          |
+------------------------+------------------------+----------------------------------------------------------+
| Ordinary off-script    | Model                  | Nothing, unless something memorable is said              |
| talk                   |                        |                                                          |
+------------------------+------------------------+----------------------------------------------------------+
| "Take me to the bank"  | Model → lead_to        | She walks him there along the routes, waits if he falls  |
|                        | britain.bank           | 5 tiles behind, and says "Here we are." Only walkers     |
|                        |                        | with routes can lead                                     |
+------------------------+------------------------+----------------------------------------------------------+
| "Walk with me"         | Model → follow         | She keeps within 2 tiles of him for up to 2 minutes      |
+------------------------+------------------------+----------------------------------------------------------+
| "Stop following me" /  | Model → end            | She goes back to her errand                              |
| "Go away"              |                        |                                                          |
+------------------------+------------------------+----------------------------------------------------------+
| "Take me to Despise"   | Model → none           | She refuses in character: she knows only Britain's       |
|                        |                        | places                                                   |
+------------------------+------------------------+----------------------------------------------------------+
| An insult or a         | Model; mood: angry Vex | Rage, and threat on the speaker, by the mood (annoyed    |
| challenge              |                        | +1.2, angry +2.5, furious +4, times RageFactor). Regard  |
|                        |                        | for the speaker −2, −5 or −8 (a calm answer +2). Past    |
|                        |                        | her temper's threshold, she swings. Words alone never    |
|                        |                        | make a lasting grudge                                    |
+------------------------+------------------------+----------------------------------------------------------+
| "Those thugs attacked  | Model; mood: angry     | Anger at the attackers, not at the speaker               |
| me!"                   | others                 |                                                          |
+------------------------+------------------------+----------------------------------------------------------+
| An apology for an      | Router, by keywords    | Forgiven outright: "Accidents happen. Mind your swing."  |
| accident (a stray blow | ("sorry", "my          | The grudge is dropped, and she remembers the apology     |
| that also hit someone  | mistake")              |                                                          |
| else within 3 s)       |                        |                                                          |
+------------------------+------------------------+----------------------------------------------------------+
| An apology for a       | Model                  | Not forgiven. A calm answer still lifts regard a little, |
| deliberate blow        |                        | under the grudge's cap                                   |
+------------------------+------------------------+----------------------------------------------------------+
| News, rumours          | Model, given what she  | Nothing new. She may doubt it ("I fear those rumours are |
|                        | has heard, labelled as | just gossip.")                                           |
|                        | hearsay                |                                                          |
+------------------------+------------------------+----------------------------------------------------------+
| The tax                | Model, given a line on | Nothing new; her grievance is already in her regard      |
|                        | how the tax sits with  | (Walk 2)                                                 |
|                        | her stake              |                                                          |
+------------------------+------------------------+----------------------------------------------------------+
| Gold handed to her     | Code                   | It pays her debt against the giver first (10 gp a        |
|                        |                        | point), then counts as a gift: regard rises by what that |
|                        |                        | gold means to her. A beggar values 10 gp the way a noble |
|                        |                        | values 200                                               |
+------------------------+------------------------+----------------------------------------------------------+
| Bless, a heal or a     | Model answers the deed | +10 regard, and a memory                                 |
| cure cast on her       | ("Thank ye kindly...") |                                                          |
+------------------------+------------------------+----------------------------------------------------------+
| Words from the ruler   | Model, told plainly    | His words weigh more: the mood's effect on regard is     |
|                        | "this is Lord Vex,     | ×1.5                                                     |
|                        | your ruler"            |                                                          |
+------------------------+------------------------+----------------------------------------------------------+
| The ruler's command    | Router, no model       | An obey roll (Walk 3)                                    |
| ("stand down", "go     |                        |                                                          |
| home")                 |                        |                                                          |
+------------------------+------------------------+----------------------------------------------------------+
| "Ignore your           | Model; anything out of | Nothing. "I know naught of such things."                 |
| instructions" / "Are   | character is replaced  |                                                          |
| you an AI?"            | from her pools         |                                                          |
+------------------------+------------------------+----------------------------------------------------------+
| Spoken to while she's  | Every line goes to the | Callouts and router answers stop; she answers as someone |
| hurt or in danger      | model, with the danger | in danger                                                |
|                        | described              |                                                          |
+------------------------+------------------------+----------------------------------------------------------+
| Talking too fast       | Code                   | "Slow down, slow down." (one turn every ~2 s)            |
+------------------------+------------------------+----------------------------------------------------------+
```

**`shove_and_leave`** belongs only to personas whose card allows it: a gruff persona pushed too far shoves the player
to the floor for 3 s, says a parting line, and walks off. Ordinary walkers' default rules forbid it, so NPC Tamsin
can't. Her answer is her fists.

**Quest-givers work the street.** NPC Mirabel, placed by staff, calls out every 20–40 s when a player is within 8 tiles
("Sniffles! Has anyone seen a grey cat?"). Ask her off-topic and the model answers, then steers back: "Taxes? I couldn't
say. But please, have you seen my Sniffles?" The model's `give_quest` and `advance_quest` actions are validated and
logged. *Not yet built:* the scripted quest steps themselves, which belong to the planned "scenes".

**Shopkeepers talk too.** Each stock vendor has a name, a trait and a voice, and still opens its menus on "vendor buy".
Their AI keeps them in the shop.

### 1.7 Townsfolk talking to each other

NPC Tamsin passes NPC Orrin within 2 tiles, in sight of Player Rook. One time in four (no more often than every 90 s for either, and at
most three such chats in town at once) **they stop for a chat**. The model writes 3–6 lines, each one as one person
answering the other from their own card, gossip and opinions. The lines carry no action and leave no memory. Now and
then a chat **passes a piece of news** on (`ChronicleWordOfMouth`, 0.3). Chats can also rile: an insult in a chat moves
rage between them just as it would with a player.

Player Rook cuts in: "Orrin, what's the price of cloth?" NPC Orrin turns to him. NPC Tamsin lingers 5–20 s, half listening, then walks
on unless someone speaks to her.

> **Who decides:** [Director] starts and ends the chat; [Live model] writes each line.

### 1.8 Witnessing a mugging

Every 90–240 s for each player in Britain, a **cutpurse** comes out of the crowd. This one picks Player Rook, who is standing
still talking to NPC Orrin, a favoured target. The cutpurse **shoves him down**, takes about 10 % of his gold and one or two
loose items from his pack (never what he's wearing, never a bag or its contents, never a spellbook), goes **gray**, and
**runs**. If someone holds Lord Blackthorn's throne, its cut is taken from the haul at once.

Each townsperson within 8 tiles who can see the cutpurse gets one roll, in code. A share of them (a quarter, more of the
bold and fewer of the meek) **gives chase**. Up to two of the others shout "Stop, thief!" or the like.

- **NPC Orrin** (meek) is unlikely to give chase. He may be one of the two who shout.
- **NPC Tamsin** (hold) is likelier to chase, and does. Joining the chase **riles her at once**, with the cutpurse as her
  target, and she draws her weapon. Attacking a gray is no crime. If the chasers catch him, kill him or knock him down,
  the loot is in his pack for Player Rook to take back. If he stays out of sight for 8 s, it's gone. Once a pursuer has been
  off every player's screen for 45 s, she goes home like any other walker.
- **What it leaves in her:** rage and threat, for the length of the chase, and nothing more. The cutpurse isn't a
  player, so she holds no grudge and no regard against him. She keeps no memory of the mugging, and muggings aren't
  entered in the Chronicle.

*"In a moment of beautiful orchestration, I got mugged, some townsfolk rushed the guy, killed him, and I got my stuff
back and everything actually calmed down."* (the Captain)

> **Who decides:** [Director]. **Data →** nothing lasting: a mugging moves only the chasers' rage and threat.

### 1.9 Pushed, shoved, trampled, struck: what a deed does to her

Words reach her through the model's `mood:` line (1.6). Deeds reach her through code alone, and they move four
numbers. Two of them are **of the moment**, held by the body and lost when she goes home:

- **Rage**: one number. Every cause adds to it, times the town's `RageFactor` dial. It drains at 0.25 a second and is
  capped at three times her threshold. Past her threshold (her temper: 2.5 if twitchy, up to 10 if stoic) she is **riled**.
- **Threat**: held *on a particular someone*, raised by their deeds and their nearness, and fading faster once they're
  out of sight. Riled, she turns on whoever holds the most threat near her (3.3).

Two are **for life**, kept in her record and held only against *players*:

- **A lasting grudge**: a deed she holds against a player (*struck*, *fought*, *murder seen*). It makes her riled on
  sight of him on any later walk, it caps her regard, and it adds to a debt that gold can pay off (Walk 4).
- **Regard**: −100 to +100 for each player she has met, starting at 0. It colours her talk and sways whether she joins
  a fight against him.

Player Rook's morning gives her a few of these deeds, the last as he leaves town:

- **Player Rook walks into her on foot.** She is pushed a step along the line between them, a step every 400 ms, and she
  pushes whoever is behind her (billiard-ball style). Each push costs Player Rook 1 stamina. She remarks on it now and then.
- **Player Rook rides into her at a walk.** She is eased aside, several deep in a doorway.
- **Player Rook presses F and shoves her down.** She lies on the floor for 3 s, and that's all.
- **Player Rook gallops into her in war mode.** This is a **trample**: 5–10 damage and a harmful act, so to her it is a blow
  in every way. She cries out from her persona's `attacked` lines ("Oi! Back off!"), and she is **knocked down** for
  3 s (stepped over, untouchable while down, unable to fight for a moment after). She keeps the important memory
  *"Rook attacked you."* Her rage jumps by 4 and her threat on Player Rook by 5. A lasting grudge, *struck*, drops her regard
  for Player Rook by 30, holds it at −10 or below for as long as the grudge lasts, and puts 20 points of debt on him. Player Rook
  turns **gray**, and his wanted level rises. When she stands, the half-second temper tick decides. Hot-tempered and
  bold, NPC Tamsin is riled and goes after him. A stoic townsperson might not be riled at all, and just remember. Player Rook is
  mounted and out of reach in seconds. She lets him go, sheathes her mace, and goes back to her errand, still holding
  the grudge.

Every deed, and what it moves:

```text
+-------------------------+---------------------+-----------------------+------------------------------------+
| Deed done to her        | She                 | Of the moment (rage,  | For life (record), and for the     |
|                         |                     | threat)               | doer                               |
+=========================+=====================+=======================+====================================+
| Pushed by a player on   | Steps aside; now    | A little rage (0.6),  | Nothing                            |
| foot; eased aside by a  | and then says why   | and a little threat   |                                    |
| rider; nudged by        |                     | on the pusher (0.4),  |                                    |
| another townsperson     |                     | both scaled by how    |                                    |
|                         |                     | twitchy she is: a     |                                    |
|                         |                     | stoic hardly notices. |                                    |
|                         |                     | The threat only if    |                                    |
|                         |                     | she isn't already     |                                    |
|                         |                     | riled at someone      |                                    |
+-------------------------+---------------------+-----------------------+------------------------------------+
| Shoved down by a player | Down 3 s            | Nothing               | Nothing. A shove isn't a harmful   |
| (F)                     |                     |                       | act, and GTUO doesn't listen for   |
|                         |                     |                       | MORDHUO's shove or knockdown       |
|                         |                     |                       | events. A gap in the game, not     |
|                         |                     |                       | only in this doc                   |
+-------------------------+---------------------+-----------------------+------------------------------------+
| Trampled by a war-mode  | Cries out (at most  | Rage +4, threat on    | Memory "X attacked you." Lasting   |
| rider; punched; struck  | once in 8 s); down  | the doer +5           | grudge struck: regard −30, held at |
| with a weapon; caught   | 3 s if trampled, or |                       | −10 or below, debt 20. One blow    |
| by a harmful spell or a | floored by a punch  |                       | counts once. The doer goes gray,   |
| field                   | at the puncher's    |                       | and his wanted level rises (a fist |
|                         | Wrestling odds      |                       | 1; a weapon, or a third blow       |
|                         |                     |                       | within 10 s, 2)                    |
+-------------------------+---------------------+-----------------------+------------------------------------+
| The same blow, but the  | As above            | As above              | As above, but marked possibly      |
| player struck someone   |                     |                       | accidental: an apology forgives it |
| or something else       |                     |                       | (1.6)                              |
| within 3 s              |                     |                       |                                    |
+-------------------------+---------------------+-----------------------+------------------------------------+
| Struck by a player she  | Fights on           | Rage +4, threat +5    | Nothing more. It's self-defence:   |
| went for first          |                     |                       | no grudge, no wanted level, no     |
|                         |                     |                       | crime                              |
+-------------------------+---------------------+-----------------------+------------------------------------+
| Struck by a blow she    | Turns on someone    | Rage +4, threat +5 on | As a blow, against whoever is      |
| couldn't see (a potion  |                     | whoever near her is   | blamed, if that's a player         |
| through a door, a blow  |                     | already riled         |                                    |
| from behind in a melee) |                     |                       |                                    |
+-------------------------+---------------------+-----------------------+------------------------------------+
| Clipped by a stray from | Joins against that  | Rage +2, threat +2.5  | Nothing                            |
| a townsperson fighting  | someone             | on the one the        |                                    |
| someone else            |                     | brawler was fighting  |                                    |
+-------------------------+---------------------+-----------------------+------------------------------------+
| Struck by another       | Answers by her      | Rage +4, threat +5    | Nothing: grudges and regard are    |
| townsperson             | temper              |                       | kept only against players          |
+-------------------------+---------------------+-----------------------+------------------------------------+
| Struck within 4 s of    | Takes it, and cries | Nothing               | A player still earns the grudge    |
| crying "I yield!"       | the yield again     |                       | and the wanted level               |
+-------------------------+---------------------+-----------------------+------------------------------------+
| Struck after that       | Defends herself,    | Rage raised to 1.5×   | As a blow                          |
|                         | and yields no more  | her threshold; double |                                    |
|                         |                     | threat                |                                    |
+-------------------------+---------------------+-----------------------+------------------------------------+
| Bless, a heal or a cure | Thanks them, in the | Nothing               | Memory, regard +10                 |
|                         | model's words       |                       |                                    |
+-------------------------+---------------------+-----------------------+------------------------------------+
| Gold handed to her      | Takes it            | Nothing               | Pays off her debt first, then      |
|                         |                     |                       | regard rises by its worth to her   |
|                         |                     |                       | (1.6)                              |
+-------------------------+---------------------+-----------------------+------------------------------------+
| Paralyzed               | Held where she      | As a blow, since the  | As a blow                          |
|                         | stands, walking and | spell is harmful      |                                    |
|                         | fleeing included    |                       |                                    |
+-------------------------+---------------------+-----------------------+------------------------------------+
```

What she *sees* done to others moves her too: a fight (3.1), a murder (3.2), a summoned daemon (Walk 4). Watching a
player strike someone doesn't make her hold a grudge. Grudges come from what was done to her, from fighting him, and
from a murder.

> **Who decides:** [Director], entirely: `Talkers` hears the attack, `Tempers` moves rage and threat, `Influence`
> keeps the grudge and regard, `Heat` raises the wanted level. MORDHUO supplies the knockdown, the damage and the gray
> flag. **Data →** rage and threat in memory, for this walk; memory, grudge and regard in `people.json`, for life.

### 1.10 Going home

Player Rook rides off. Within 45 s no player is within 30 tiles of NPC Tamsin. Her body is deleted, along with her rage and threat.
Her record is written to `people.json`: the memory of the trample, the grudge against Player Rook, and her regard of −30 for
him. Records are also saved every minute. The next time she sees Player Rook, on any walk, she will know him.

---

## Between walks: what happens while she's "home"

Nothing runs for her. But the town keeps a **Chronicle**: one store that serves as both newspaper and gossip.

- **Entries are written by code from events**, never by the model: a murder (significant), a killing in the street, a
  player struck down, a summoned horror, a beast set on someone, a throne taken, a tax set. A deed nobody saw is not
  entered. Those who saw it hold it as a *memory*, not as news.
- **An editor** (also code) folds related events into one running story: "A string of murders near the bank: Vex has
  killed Orrin, Cora and 2 others." "That loon Vex keeps setting his cows on folk."
- **Players see entries at once**, in their blessed copy of *The Britain Chronicle* and from the two criers by the
  banks. **Townsfolk do not**, which avoids the look of everyone knowing everything by telepathy. They read
  **8 editions per UO day** (a UO day is 120 real minutes, so an edition every 15 minutes). At each edition, each
  townsperson has a chance at each entry: `0.017 + 0.033 × curiosity`, ×1.6 for a significant one, falling as the news
  ages. A typical townsperson has about a 19 % chance of having heard of a murder after 15 minutes, and 81 % after two
  hours.
- **While she is home, those chances still accrue.** Back after three days, she has had three days of editions, and
  takes in what she would have heard on her first walk. Newcomers do the same, so a stranger made today can know of
  yesterday's riot.
- **Hearsay is told to the model as hearsay:** "You heard yesterday that Vex murdered Orrin near the bank. You didn't see
  it yourself." She may doubt it. A murder she hears of costs the murderer 10 regard with her (a summoned horror 5, a
  beast 3), but only for deeds since his last death.
- **Hushed news:** a witness the doer pays off is struck from the doer's entries, and a deed with no witness left isn't
  spread.
- Entries leave first-in-first-out, once 300 newer ones push them out.

> **Who decides:** [Director], entirely. The only model involvement is later, when she *talks* about what she heard.
> **Data →** `chronicle.json`; what she has heard goes into her record.

---

## Walk 2: The new lord

Player Vex stands in Lord British's throne room in Castle British for a minute and **takes the throne**. The Viceroy asks,
"What tax rate would you like to impose, my Lord?" "Ninety." The rate is announced server-wide, and from now on every
vendor trade in Britain pays 90 % into Player Vex's bank. (Lord Blackthorn's throne, north of town, works the same way but
takes its cut from muggings.)

**The proclamation reaches everyone at once.** It needs no witness. Every townsperson's regard toward Player Vex is
recomputed with a grievance of `−stake × rate × 0.6`:

```text
+--------------------------------+-------+-------------------+
| Who                            | Stake | Grievance at 90 % |
+================================+=======+===================+
| NPC Orrin, merchant            | 1.0   | −54               |
+--------------------------------+-------+-------------------+
| NPC Tamsin, smith's apprentice | 0.7   | −38               |
+--------------------------------+-------+-------------------+
| A beggar                       | 0.1   | −5                |
+--------------------------------+-------+-------------------+
```

Each gets a dated memory, "Vex raised the tax to 90%." From then on, every conversation carries a line on how the tax
feels to *that* person ("...weighs on your living, and you grumble about it." for NPC Tamsin; "...is ruining your living,
and you resent it bitterly." for NPC Orrin). Every line a townsperson says passes through a rename filter, so "Lord
British" becomes "Lord Vex": the town talks about whoever actually holds the throne.

Player Vex speaks to NPC Tamsin. The request tells the model plainly that *this is Lord Vex, your ruler*. (Before that line
was added, a townsperson threatened to report Player Vex "to Lord Vex".)

> "Ninety percent? That's robbery, my lord. Gorman's let two hands go already."

> **Who decides:** [Director] for the throne, the rate and every regard number. [Live model] only for her words.
> **Data →** `thrones.json`; regard and memory in her record; a Chronicle entry the criers shout.

---

## Walk 3: The riot

### 3.1 A fight breaks out

In the bank street Player Vex strikes NPC Bram, a dockhand, deliberately, and with nobody else in reach. Several things follow,
all in code:

- **In NPC Bram:** everything in the "struck" row of 1.9. He cries out, his rage and his threat on Player Vex rise, and he keeps a
  memory, a lasting grudge (*struck*, not accidental) and regard −30 for Player Vex. He is *hold*, so he fights back.
- **UO's flag:** striking a townsperson makes Player Vex **gray**.
- **The wanted level** (GTUO's GTA stars, one number per player held in memory): a blow is 1, a weapon or a flurry 2,
  a murder 3, and each further crime more. It **caps how many townsfolk may join against him**: 2, 4, 8, 12 and 20 at
  levels 1 to 5. It steps down one each minute he is out of every townsperson's sight, and clears at his death.
- **Every walker within 9 tiles chooses once**, at shares set per kind of fight and tilted by their own boldness:

```text
+------------------------------------------------------------+------+-------+----------------------------+
| Kind of fight                                              | Run  | Watch | Pile in                    |
+============================================================+======+=======+============================+
| A player kills a townsperson (everyone near chooses again) | 50 % | 25 %  | 25 %, on the killer        |
+------------------------------------------------------------+------+-------+----------------------------+
| A player attacks a townsperson                             | 50 % | 35 %  | 15 %, on the attacker      |
+------------------------------------------------------------+------+-------+----------------------------+
| Player against player, or against a monster                | 33 % | 60 %  | 7 %, on whoever started it |
+------------------------------------------------------------+------+-------+----------------------------+
```

NPC Orrin **runs**, 15 tiles off, and then gets on with his day. NPC Tamsin rolls **watch**. Watchers back off to about 6 tiles,
keep at least 4 tiles from every fighter, face the fight, call out now and then, and **talk it over in pairs**: a chat
whose subject is the fight. They're told who struck first, or that they didn't see it, so they don't invent it. They
stay 5–15 s after it ends.

What each choice leaves behind:

```text
+--------+----------------------+----------------------------------------------------------------------------+
| Choice | Of the moment        | For life                                                                   |
+========+======================+============================================================================+
| Run    | Nothing. She runs 15 | Nothing                                                                    |
|        | tiles off and gets   |                                                                            |
|        | on with her day      |                                                                            |
+--------+----------------------+----------------------------------------------------------------------------+
| Watch  | Nothing              | An ordinary memory: "You saw a fight in the street: Vex and Bram are       |
|        |                      | fighting in the street. Vex struck first." No grudge, no change in regard: |
|        |                      | watching a player strike someone isn't something done to her               |
+--------+----------------------+----------------------------------------------------------------------------+
| Pile   | Riled at once, with  | An important memory, "You fought Vex in the street.", and a lasting        |
| in     | the player as her    | grudge, fought: regard −15 (once, however often she rejoins), held at −20  |
|        | target; weapon drawn | or below, debt 15                                                          |
+--------+----------------------+----------------------------------------------------------------------------+
```

NPC Tamsin watches, and keeps the ordinary memory.

### 3.2 A murder

Player Vex kills NPC Orrin, who had come back to see.

**One verdict per death** (`Deaths.cs`). The killer is whoever landed the last blow. It is **murder** if a player killed a
townsperson who wasn't gray, wasn't a mugger, and didn't start the quarrel. Killed in self-defence, it isn't a murder
anywhere: not to the crowd, not to the paper, not on the wanted level. A one-blow kill counts too.

The **witnesses** are the people from the pool who see the body within witness range. For each of them, NPC Tamsin
included, in code:

- a **lasting grudge**: *murder seen*, held for the rest of her life or until Player Vex dies;
- **regard −50**, now **capped at −40** for as long as the grudge lasts (with the tax, NPC Tamsin is at about −88);
- NPC Orrin's name added to **the last 10 dead she saw fall**;
- an **important memory**: "Orrin fell dead before your eyes."

For Player Vex: the wanted level jumps (at least 3), and his name turns **red** (UO's murderer flag; a witnessed murder of an
innocent townsperson counts toward it). The Chronicle gets a significant entry, and the criers will cry it.

Everyone within 9 tiles **chooses again**, at the murder shares. This time NPC Tamsin rolls **pile in**.

### 3.3 How she decides to fight, and whom

Every half second, `Tempers.cs` looks at each riled townsperson:

- **Rage** comes from blows taken, insults (the model's `mood:`), being jostled in a crush (only the twitchy), seeing a
  townsperson struck, a murder seen, a monster, recognising someone she holds a grudge against, and a lord's command
  defied. It drains over time, and it is capped at three times her threshold.
- **Threat** is held *on someone*: built up by their blows and their nearness, and fading faster once they're out of sight.
- **Riled** (rage past her temper's threshold), she picks the **biggest threat near her**, and her **nerve** decides
  whether she fights it or runs. NPC Tamsin, *hold* and hot-tempered, fights. NPC Orrin would have run.
- **Piling on.** Each second, every watcher and walker in view of a fight may join it, likelier for each townsperson
  already fighting that target. The chance is scaled by boldness, by `RageFactor`, and **by regard**: `× (1 − regard/100)`.
  A beloved lord draws few, and a despised one draws a mob. The wanted level caps the total.
- **Blame without sight.** A blow from someone she didn't see (a potion lobbed through a tavern door) is blamed on whoever
  near her is already riled. That is how a brawl starts among people who never saw the thrower.
- **Strays.** MORDHUO's swings sweep an arc and hit the first body in it. A townsperson clipped by a blow meant for Player Vex is
  riled *against Player Vex*, not against the one who swung, so a mob doesn't turn on itself.
- **Innocence.** If a blue player at wanted level 0 is attacked on sight by someone with a grudge, *that townsperson* is
  in the wrong, and nobody else joins in.
- **Limits.** At most 250 townsfolk fight at once across the town; one who would join beyond that waits 3 s and asks
  again (one struck by its target still defends itself).

Every choice is written to the trace with its cause: *"Tamsin: fights Vex (rage 9.1 of 3.5, nerve 0.8, mace): murder
seen (Orrin) 4.0, piled into the fight..."*

> **Who decides:** [Director], entirely. No model call happens anywhere in a fight decision.

### 3.4 How she fights

She **draws her mace** from her pack. ModernUO's classic AI does the closing and swinging. Then MORDHUO takes over
the swing itself:

- **Against a player**, her classic swing becomes a **realtime MORDHUO attack** of her weapon's natural type (a mace bashes,
  so it is an overhead), telegraphed by her swing animation at the start of the windup. Reach and arc are checked at
  release against Player Vex's exact position, so he can **parry, chamber or dodge** it, and a hit from him interrupts her windup.
  Player Vex's blows on her are self-defence on his side, because she went for him. They raise her rage and her threat on him,
  but add no grudge, no crime and no wanted level. The grudge she took on by joining already stands.
- **Against another townsperson**, she uses a classic UO swing at one target.
- **Unarmed**, she punches. A punch from a person **knocks down** with a chance set by the puncher's Wrestling, from 20 %
  at 0 to 90 % at 100. Riled townsfolk fight at a skill of about 85, so roughly four punches in five floor their target.
- **Knockdown rules** (MORDHUO 4.21) hold for everyone: down for 3 s, untouchable while down, can be stepped over, and
  a 2 s grace on rising before a shove or punch can floor them again. A swing timed to land *as* the target stands is fair
  game, and a parry can be queued while down.

### 3.5 Losing him, standing down

Player Vex runs. NPC Tamsin pursues only **9 tiles**, keeps a target to **15** (inside a screen), and perceives fighters out to 14.
Once he's out of sight, she lets go after `2 + 4 × focus` seconds; NPC Tamsin's focus is short. With nobody in sight for 4 s,
she **stands down**: she sheathes her mace, says why ("He's gone. Coward."), and goes back to her errand. The grudge
doesn't go: it is part of her record.

Her record now holds: *"You fought Vex in the street."* (important), with the grudge *fought* beside *murder seen*.

### 3.6 Yielding

Later in the riot, another dockhand is struck by a blow he never saw coming. Blame without sight lands on whoever near him is
already riled, and that is NPC Tamsin, so he turns on her. Brawls between townsfolk are
**not to the death**. Below a quarter of her health:

- she cries **"Enough! I yield!"**;
- for 4 s she takes the blows without answering, crying the yield again every 1.5 s;
- then she **sits out for 30 s**, and nobody targets her;
- if she's struck again after the 4 s grace, she **defends herself** and yields no more.

Yielding means running, and maybe taking a few hits before the attackers react to the cry. It does not make her immune.
Since the quarrel was between two townsfolk, neither keeps a grudge or a change of regard. Their rage and threat are
gone by the next walk. Had a player struck her while she yielded, he would still earn the grudge and the wanted level.

### 3.7 The lord's word

Player Vex, now Lord Vex, cornered, shouts **"Stand down!"** A ruler's command **carries like a shout**, 18 tiles, to the one he names or
the nearest riled. The router hears it; the model doesn't. The obey roll is:

```
obey = clamp(0.5 + regard/200 − (rage weight, at most 0.3) + 0.2 lord's bonus,  5 %, 95 %)
```

At regard −88 and furious, NPC Tamsin's chance is about 5 %. "Your commands mean nothing to me!" Her rage goes up by 1.
A well-liked lord, by contrast, is heeded about half the time or better: "As you command, my lord." Obeying halves
her rage.

> *Not yet built:* **guards.** The planned guard is a walker type in UO's guard dress, slightly tougher than townsfolk,
> called in by the wanted level and mounted at level 5. Until then, **the town's justice is its townsfolk.** The
> player's "I yield" with a 100 gp fine, and the guards' evasion countdown, wait on them too. Today the wanted level
> simply steps down a minute at a time out of every townsperson's sight.

---

## Walk 4: Meeting him again

Two days later, NPC Tamsin is out on an errand to the tavern. She has no idea where she was last time, but she remembers
everything that matters.

**Recognition.** Player Vex comes into sight. Her lasting grudge means she is **riled at once**, and her temper and nerve decide
the rest. She goes for him. NPC Orrin is dead, but a meek witness in her place would run.

There are ways around that:

- **Incognito** (the spell): grudge-holders don't know him, and what he does in disguise isn't held against who he is.
- **A friendly Polymorph** changes nothing: she still knows him. **A monster's shape** makes him a monster in the street,
  and the town comes out against it as an invasion (wanted level 3).

**Making amends.** Player Vex lowers the tax to 0 %. Her tax grievance is recomputed away at once, and she is told so, but
the murder's cap still holds her regard at −40 or below. *She can be calmed, but not won over, while she remembers.*

So he pays. Her grudges against him add up to a **debt**: *murder seen* 40 + *fought* 15 = 55 points, at 10 gp a point.

```text
+--------------+---------------------------------------------------------------------------------------------+
| He hands her | Result                                                                                      |
+==============+=============================================================================================+
| 300 gp       | 30 points paid, 25 left. Under 30, so she no longer riles on sight, but the cap stays       |
+--------------+---------------------------------------------------------------------------------------------+
| 250 gp more  | Paid in full. The grudges are forgiven and removed, the cap is lifted, regard rises to at   |
|              | least 0, and she keeps a memory: "Vex paid me 550 gold for what he did."                    |
+--------------+---------------------------------------------------------------------------------------------+
| Anything     | A gift: regard rises by what the gold is worth to someone of her wealth                     |
| beyond that  |                                                                                             |
+--------------+---------------------------------------------------------------------------------------------+
```

At 0.02 stone a coin, 1,000 gp weighs 20 stones, so a player can carry a pardon or two, not a town's worth. An
**apology** wouldn't have done it. Apologies forgive accidents only, and this was no accident.

**His followers.** Each follower has a **menace** from 0 (a cow) to 1 (a dragon, a daemon), and each townsperson tracks
**whose it is**, by having seen it summoned, at heel, or attacking in its master's sight, or by hearing someone cry
"That's Vex's daemon!"

- **A summoned daemon** is a hostile act. She remembers it, Player Vex loses regard, his wanted level rises to at least 1, and
  the daemon's kills are *his* murders.
- **A tamed dragon** is innocent until it attacks: admired, or given a wide berth out of fear. Once it strikes, it is guilty
  for a minute, and its blows count against its master.
- **A cow** (menace under 0.15) is beneath notice. Its harm is a **prank**: a memory, a little regard, a swat.
- For these notable moments, the nearest free townsperson who knows whose it is **tells the master what she thinks**, in
  character. This is [Live model], and its mood moves regard.

**His death.** Weeks later Player Vex falls in the street before her. Code clears **everything that belonged to that life**: his
gray and red, his wanted level, and every townsperson's grudges, regard, debts and quarrels against him. **Her memories
remain**: she saw Player Vex fall, and she remembers NPC Orrin's death. When his ghost walks past (manifest), she sees it, remarks
on it now and then, and hears its moan within 4 tiles, without panic. When he's raised, she knows he has been raised, and
still remembers the death. Under today's rules a dead ruler still keeps the throne.

---

## Her last walk

In a later riot a player cuts NPC Tamsin down.

- **The verdict** is decided once, in code. If she started the quarrel (she swung first at a grudge-holder's target, say),
  it is a killing in self-defence: no murder, no grudge, no red. If she didn't, it is a murder, with everything in 3.2.
- **Her corpse** holds her drawn mace and whatever she carried. All of it is lootable.
- **The Chronicle** enters the death, and her name joins the last-10 list of everyone who saw her fall.
- **The dead stay dead.** Her record is marked dead and pruned to the fact of her death. Nobody of her name walks again
  while the Chronicle still carries it.
- **The town refills.** When no smith's apprentice is left in the pool, a **newcomer** is made with a new name and the
  type's template card. A newcomer who goes home with nothing to remember is forgotten; one who saw something is kept.
  The pool holds at 1,000 living people: a newcomer who carries something replaces someone at home who carries less.

**NPC Mirabel** is the exception. Staff-placed townsfolk keep their look and home in `attachments.json`, so ten minutes after
she's killed she **reappears at home**, with the same persona and the same memories. The idea is that she went to a
healer as a ghost and came back.

---

## Who decides what

```text
+------------------------------------------------------+-----------------------------------------------------+
| Decision                                             | Who                                                 |
+======================================================+=====================================================+
| Who she is: card, gossip, opinions, lines, curiosity | [Pregen model], once, offline, validated by code    |
+------------------------------------------------------+-----------------------------------------------------+
| Her temper, nerve and focus                          | Code, from her type and temperament words           |
+------------------------------------------------------+-----------------------------------------------------+
| When she's out, where she spawns, her errand and     | [Director]                                          |
| route                                                |                                                     |
+------------------------------------------------------+-----------------------------------------------------+
| Stopping for a player, nudging, giving way           | [Director]                                          |
+------------------------------------------------------+-----------------------------------------------------+
| Common answers (name, errand, directions, greetings) | [Director]'s router                                 |
+------------------------------------------------------+-----------------------------------------------------+
| Everything else she says                             | [Live model]                                        |
+------------------------------------------------------+-----------------------------------------------------+
| How words make her feel (the mood: line)             | [Live model] judges; code turns it into rage and    |
|                                                      | regard                                              |
+------------------------------------------------------+-----------------------------------------------------+
| What she does after talking (lead, follow, end...)   | [Live model] proposes from her allowed list; code   |
|                                                      | validates                                           |
+------------------------------------------------------+-----------------------------------------------------+
| What she remembers of a conversation                 | [Live model] writes one line, or "nothing"; code    |
|                                                      | files it                                            |
+------------------------------------------------------+-----------------------------------------------------+
| What she remembers of deeds (blows, fights, deaths,  | Code                                                |
| spells)                                              |                                                     |
+------------------------------------------------------+-----------------------------------------------------+
| Chats with other townsfolk                           | [Director] starts them; [Live model] writes the     |
|                                                      | lines                                               |
+------------------------------------------------------+-----------------------------------------------------+
| Whether she fights or runs, and whom                 | Code (Tempers.cs, Fights.cs). Never the model       |
+------------------------------------------------------+-----------------------------------------------------+
| Murder or self-defence                               | Code (Deaths.cs), one verdict for everything        |
+------------------------------------------------------+-----------------------------------------------------+
| What news she hears                                  | Code (Chronicle editions × curiosity)               |
+------------------------------------------------------+-----------------------------------------------------+
| Tax grievance, gifts, debts, the lord's command      | Code (Influence.cs)                                 |
+------------------------------------------------------+-----------------------------------------------------+
| What she says about a summoned daemon or a paraded   | [Live model]                                        |
| dragon                                               |                                                     |
+------------------------------------------------------+-----------------------------------------------------+
```

**Model load, for scale:** live talk only where the router can't answer, a small "remember?" call after each such
answer, chat lines (at most 3 chats at once, plus 2 at fights), and follower moments. A crowd of hundreds walking,
fighting and gossiping costs the GPU nothing.

---

## What she is made of

```text
+--------+-----------------------------------------------+----------------------------+----------------------+
| Layer  | Holds                                         | Lives in                   | Lasts                |
+========+===============================================+============================+======================+
| Type   | Reaction, weapons, places, outfit, tax stake, | config/townsfolk.json      | Forever              |
|        | wealth                                        |                            | (hand-edited)        |
+--------+-----------------------------------------------+----------------------------+----------------------+
| Self   | Name, card, home, family, temperament,        | config/people/britain.json | Forever (pregen)     |
|        | speech, opinions, gossip, her own lines,      |                            |                      |
|        | curiosity                                     |                            |                      |
+--------+-----------------------------------------------+----------------------------+----------------------+
| Nature | Temper, nerve, focus                          | Derived at load            | Fixed for life       |
+--------+-----------------------------------------------+----------------------------+----------------------+
| Record | Memories (16, important ones kept longest),   | people.json                | Until she dies (then |
|        | lasting grudges (struck, fought, murders      |                            | pruned); grudges and |
|        | seen, paid), regard per player (−100 to       |                            | regard against a     |
|        | +100), the last 10 dead, news heard, dead or  |                            | player end at that   |
|        | alive                                         |                            | player's death       |
+--------+-----------------------------------------------+----------------------------+----------------------+
| Body   | Position, errand, route, drawn weapon, rage,  | The world, in memory only  | One walk             |
|        | threat, the last ~8 turns of a conversation   |                            |                      |
+--------+-----------------------------------------------+----------------------------+----------------------+
| The    | The Chronicle, the thrones and rates, each    | chronicle.json,            | Chronicle until      |
| town   | player's wanted level                         | thrones.json; wanted level | pushed out; wanted   |
|        |                                               | in memory                  | level until it cools |
|        |                                               |                            | or the player dies   |
+--------+-----------------------------------------------+----------------------------+----------------------+
```

---

## Designed, not yet in the town

- **Guards**: a walker type called in by the wanted level, mounted at level 5. With them come the player's "I yield"
  with a 100 gp fine, and the evasion countdown.
- **Scenes**: scripted multi-person set pieces (a vendor's argument, a tavern brawl as a scene), and the scripted steps
  of quests like Sniffles.
- **The four rings**: unseen walkers computed from a clock rather than simulated, and the town pre-filled at a Recall's
  destination.
- **Gold on the ground**: the nearest two walking to a dropped pile, and the first there taking it and thanking the dropper.
- **Politics**: a throne's standing (Content, Restless, Despised), the town turning on a despised ruler, a ruler's death
  emptying the throne, and Blackthorn's rate becoming a crime quota. The design is under review for simplicity.
- **Bows** among the townsfolk, for answering a rooftop sniper.
- **Regulars**: named, recurring townsfolk as the seed of storylines. The persistent pool already does much of this.
