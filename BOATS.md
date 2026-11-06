### Boats

# Standard Commands (written by Gemini)

Here is the complete reference list of standard Ultima Online (UO) boat commands. All commands must be spoken aloud in-game by the ship's owner or someone with co-owner/friend permissions on board.

Basic Movement & Navigation

Forward (or Unfurl sail): Move forward at normal speed.
Backward (or Back): Move backward at normal speed.
Left (or Port): Move directly to the left (strafe) without turning.
Right (or Starboard): Move directly to the right (strafe) without turning.
Forward left: Move diagonally forward and to the left.
Forward right: Move diagonally forward and to the right.
Backward left (or Back left): Move diagonally backward and to the left.
Backward right (or Back right): Move diagonally backward and to the right.
Speed & Direction Control
One: Move exactly 1 tile in the direction the ship is currently facing, then stop.
Slow forward: Move forward at a reduced speed.
Slow backward (or Slow back): Move backward at a reduced speed.
Slow left: Move left at a reduced speed.
Slow right: Move right at a reduced speed.
Turn left (or Port turn): Rotate the ship 90 degrees counter-clockwise.
Turn right (or Starboard turn): Rotate the ship 90 degrees clockwise.
Turn around (or Come about): Rotate the ship 180 degrees.
Stop (or Furl sail): Instantly stop all vessel movement.

Anchoring & Boarding
Drop anchor (or Raise anchor): Toggles the anchor. Dropping the anchor stops the ship from moving and prevents it from being commanded until raised.
Raise tiller (or Lower tiller): Raises or lowers the tillerman/tiller interface.
Plank: Toggles the gangplank open or closed (you can also double-click the gangplank directly).

Modern / High Seas Expansion Commands (not sure if ModernUO supports these)
(For servers running High Seas expansion mechanics)
Start tracking: Commands the tillerman to start tracking nearby vessels.
Stop tracking: Stops vessel tracking.
Emergency stop: Performs an immediate hard stop.

# New Boats Overview:  Smooth movement, Fly, Submerge, and Torpedoes

Add an assortment of boat deeds to the [Genarena chests, and add some to the existing chests so I don't have to re-run [Genarena]

0.  Basic boat "bobbing" animation up and down in the water when sitting on the water, subtle but visible.
1.  Player boards boats, which have HP and can be incapacitated and destroyed with damage spells, arrows just like a player can be hit (no melee damage can be put on them however)
2.  Stands next to tiller and says "I have the bridge", switches to new Control Mode until saying "Release bridge".
3.  During new Control Mode, the Boat Captain player's movement is frozen, right-click moves the boat just like horses, same speed (2x slower accel/decel, but same top speed)
4.  "Ascend" raises the boat into the air, smoothly over 3s, shadow below.  Can fly over land.
5.  "Descend" lowers an airborne boat back to the water.  If on ground, it lands but then cannot move until ascent again
6.  "Submerge" when on water and not airborne submerges the boat smoothly over 3s beneath the waves with a visible periscope.  Players on the boat see an outline of the boat they're on, but players not on the boat cannot see it
7.  "Surface" when submerged ascends the boat back to the surface gradually over 3s
8.  "Fire tube 1", "Fire tube 2", and "Fire tubes 1 and 2" launch torpedoes from the bow which travel straight for 10 tiles before fading away, contact with boats does damage
9.  "Fire tube 3", "Fire tube 4", and "Fire tubes 3 and 4" launch torpedoes from aft traveling the other way
10.  Max simultaneous active torpedoes = 2.  Torpedoes travel at 2 tiles per second.
11.  Torpedo impact utilizes explosion magery spell animation to indicate hits
12.  Add a [Gtuo panel variable to enable/disable New Boats at any time.
13.  1 torpedo forces a submerged boat to surface, airborne boats cannot be hit by torpedoes (some appropriate shop item in appropriate quantity in boat hold.)  5 torpedoes incapacitates.  10 sinks it and everyone still on board dies.  1 torpedo damage = 1 GM ebolt vs a 0 resist player, arrows should work too based on however much damage they do relative to a GM ebolt.  This should enable calculation of boat HP and damage from various spells and weapons.  Any spell that affects a player should affect a boat.
14.  Boat fuel: Boat movement requires coal, however much boat hold can carry, consumes at 1 per tile of movement.  Airborne/Submerged cost 2 per tile.
15.  Torpedoes are 'rolling pins' (lol) bought from the baker and must be placed in the boat hold prior to firing them.  bow/aft tubes drain pins same way from the hold.  We should be able to re-use the rolling pin art as the torpedo itself in the water.
16.  Airborne or submerged boats when incapacitated return to normal surface and stop moving with some kind of visible "incapacitated" indicator (listing the boat 30 degrees as it bobs up and down on the surface would be nice if reasonable)
17.  If there is 1000gp in the boat's hold, it can be spent on a "repair" command that takes 60 seconds
18.  Players on one airborne boat above another boat can stop their boat there, extend their plank, walk off, and fall down onto the incapacitated boat if they're lined up properly, if they are not and they fall into the water, they die instantly.
19.  LATER:  Eventually I'd like surface pitching, heaving, rolling, wallowing but before we get into that I think the water itself will need to be overhauled, which is a much larger separate project.
20.  Steering:  horse style, not walking style.
21.  Periscope art:  not sure, see what you can find, inspect Spyglass, Telescope, Sewer Pipe, Gargoyle Lighthouse Lens, Mounted Spyglass

---

# Feasibility and plan *(Claude, 2026-11-01; revised with the Captain's answers; B1 to B3 built)*

**Verdict: feasible.** Most of it sits on systems MORDHUO already has. The hard core is smooth movement of a multi
with people walking on it. Item numbers below are the list above (0-21).

## What already exists

- **ModernUO's pre-T2A boats work as they are** (`Multis/Boats/`): six types (small, small dragon, medium, medium
  dragon, large, large dragon) with deeds, planks, hold, tillerman, keys, dry-docking and decay. The speech commands
  arrive as `speech.mul` keyword IDs (`BaseBoat.OnSpeech`). Pre-High Seas pace: one tile every 0.75 s slow, three
  every 0.75 s fast (4 tiles/s). High Seas commands (tracking, emergency stop) are off, since `Core.HS` is false. The
  "Standard Commands" list above is a general one; what works here is ModernUO's pre-HS set. The hold takes 400
  stones and 125 stacks (ModernUO's container defaults), and nothing can be put in or taken out while the boat moves.
- **ClassicUO already draws a boat and everything on it with one shared pixel offset between tile steps**
  (`BoatMovingManager`). That is the drawing half of smooth movement.
- **MORDHUO pieces to reuse:** the horse's heading, turn rates, ease-in and skid (4.17, 4.23); projectiles and their
  end/fade packets (`0x83`/`0x84`, `Ballistics`), point effects (`0x85`); the jump's raised drawing and ground shadow
  (4.37); aimed magery's "whoever stood on the clicked tile" (4.7), which a boat's deck can extend; the GenArena
  chests, which restock from a list in code; `MordhuoVendorStock`, which already adds the carrot to vendors' stock.

## The finding that comes first

**A MORDHUO player standing on a moving boat is snapped on every boat step.** `MovementController.Tick` treats any
tile change it didn't make as a teleport: it resyncs to the tile's centre, resets the client's prediction and sends
observers a teleport. A classic boat moves its passengers by setting `m.Location`, so with today's code a passenger
jumps to the middle of a tile every 0.25-0.75 s. MORDHUO has never been tested on a boat; I expect it plays badly now.

**The fix is the core of the whole feature:** the shared sim gets a **moving platform**. A player aboard keeps a
position on the deck, and each tick the deck's motion is added to it, on the server and in the client's prediction
alike, so the two stay exact. The boat itself gets a fixed-point position like a player's. Its tile is the one
containing that position. Each tile crossing is applied as ModernUO's own boat step (`CanFit`, then everything aboard
shifted), so every tile-keyed system keeps working, as with players (§4 of MORDHUO.md). The client draws the multi
and its contents at tile + fractional offset. This is the largest single piece, and it changes the sim, so **server and
client go together** (a player-package rebuild).

## Settled

| # | Item | Settled as |
|---|---|---|
| 3, 20 | Steering | **Horse style** (Captain): right mouse steers the heading at the horse's turn rates, with half its acceleration and braking; no strafing. **Top speed (Captain): 2 tiles/s on the water or airborne, 1 tile/s submerged** (UO's own fast boat makes 4). The art has four facings (the N/E/S/W multis), so the heading is continuous and the drawn boat is the nearest of the four. Crossing a 45° boundary turns the boat a quarter, rotating the deck and everyone on it, refused (the heading held at the boundary) when the new footprint doesn't fit. Running aground at speed: stopped dead, like a horse's crash, no damage (my default) |
| 12 | The switch | **A MORDHUO setting, shown in the `[Gtuo` panel** (Captain: agreed). The setting is MORDHUO's (`Configuration/Mordhuo/boats.json`, `Enabled`, and `[NewBoats on|off`), so a MORDHUO shard has it without GTUO (GTUO Ruling 16); GTUO's panel shows and sets it, since GTUO may depend on MORDHUO. Off: the new commands are ignored, an airborne boat descends and a submerged one surfaces, and boats sail classically |
| 13 | Torpedo outcomes | A submerged boat struck surfaces; an airborne boat can't be struck by one; 5 incapacitate, 10 sink with everyone aboard, and **a sunk boat is gone for good, hold and all, nothing to loot** (Captain). **Numbers:** a GM Energy Bolt against 0 resist is `Random(24, 18)` x 1.2 = **28.8-49.2, 39 on average**, so a boat has **390 HP**, incapacitated at 195 and sunk at 0. ModernUO doubles spell damage on non-humans; a boat takes the player formula. Melee: none |
| 14 | Fuel | **Coal from the hold, 1 a tile; 2 a tile airborne or submerged** (Captain). Pre-T2A UO has no coal, so a new item: **"coal", the iron-ore pile (0x19B8) hued near-black**, weight 0.1, **sold by the cook beside the rolling pins** (Captain). The hold's 400 stones carry 4,000, less what else is stowed: about 33 minutes at full speed on the water, 17 airborne, 33 submerged (half the coal goes twice as far at half the speed). Empty: the boat coasts to a stop; airborne it descends, submerged it surfaces (my default) |
| 15, 8-10 | Torpedoes | **Rolling pins from the hold, one each** (Captain), drawn on the water with the rolling pin's art (0x1043). **The cook sells them** (2 gp; ModernUO's baker doesn't, so the cook it is, Captain). Bow tubes 1-2 forward, stern tubes 3-4 aft, **3 tiles/s** (Captain; faster than any boat, so none overtakes its own), gone after 10 tiles (the existing fade), stopped by land, at most 2 in the water per boat |
| 21 | Periscope | From the candidates (`ref/spritesheets/boats-art-candidates.png`, 1998 art only): the **wooden pole (0x01F3)** stands like a mast, with the **spyglass (0x14F5)** on top of it, both placed above the submerged boat for everyone to see. The "telescope" and "lighthouse" IDs are pieces of a dome and a roof, not a scope; the gargoyle lens and the mounted spyglass aren't pre-T2A art |
| — | Deeds | All six types, in the bandages-and-potions chest (Captain: agreed). Existing chests fill at their next restock or opening, no `[GenArena`. The arena is inland: deeds are carried to the docks |
| 1, 13 | Spells on a boat | **Damage only** (Captain): Paralyze, Poison, Curse, Bless, heals and the rest do nothing to a boat |
| 1, 13 | Who a hit hurts | **Passengers aren't hurt when their boat is hit** (Captain), unless a spell is cast at the player themself: the direct spells (Explosion, Lightning and the like) clicked on someone aboard hit that person, not the boat. **Projectile spells (Magic Arrow, Fireball, Energy Bolt) and arrows hit the boat** when the hull is what they meet. **Summons** (energy vortexes, blade spirits, daemons...) may be cast onto an enemy deck; they attack the players there, never the boat |
| 5 | Setting down | **Anywhere, no restrictions** (Captain): on water it floats, on land it sits where it comes down (trees, roofs, slopes alike) until it takes off again |
| 18 | The plank drop | **No fall damage** (Captain). The whole challenge is landing on another boat's deck (hard to judge in isometric view, which is the fun of it). **Water: death.** The fallen floats half-submerged, bobbing, for 2 s, then dies; the corpse floats and bobs too. **Land: a fixed 50 hit points** (Captain): with 50 or fewer left, the fall kills (a player built on little Strength may never survive one); **nothing if the boat is at the lowest airborne level** |

## Item by item (the rest)

| # | Item | Size | Notes |
|---|---|---|---|
| 0 | Bobbing | Small | Client-only: a slow vertical offset on the multi and everything aboard, from a clock all clients share, so everyone sees the same bob. Passengers bob with the deck |
| 1 | Boat HP; spells and arrows | Medium | Three paths: **flying shots and missiles** meet the hull in flight (`Ballistics` already meets multi parts; the hull becomes a body for them); **spells clicked on the deck** go to the boat when no mobile is on that tile; **area and field spells** take in boats in their area |
| 2 | "I have the bridge" / "Release bridge" | Small | Matched on the spoken text (not `speech.mul` keywords), within reach of the tiller |
| 4-5 | Airborne: take off, ascend, climb, descend | Medium-large | See *Depths and altitude* below. Z rises and falls over 3 s a step (server steps, client smooths). Passengers rise with the boat; people on the ground can walk under it. The shadow is the jump's, in the footprint's shape |
| 6-7 | Dive, surface | Medium-large | See *Depths and altitude* below. **The deep is safe from torpedoes** (Captain); a hit at periscope depth forces the boat to the surface. **Per-client visibility**: outsiders are sent the multi's removal (and its passengers', or they'd stand on the water); at periscope depth the scope is placed for everyone. The crew's own client draws the boat dimmed while under (a boat-state message to clients) |

### Depths and altitude *(Captain, 2026-11-01)*

Five levels, one command a step:

| Level | Reached by | Speed | Seen by outsiders | Fires torpedoes |
|---|---|---|---|---|
| Deep | "dive" at periscope depth | 1 tile/s | Nothing | No |
| Periscope depth | "dive" on the surface | 1 tile/s | The periscope only (it does nothing: it shows the depth and can be spotted) | Yes |
| Surface | "surface" at either depth | 2 tiles/s | The boat | Yes |
| Airborne, lowest | "take off" (surface only) or "ascend" (surface or either depth) | 2 tiles/s | The boat and its shadow | No (torpedoes run at the waterline) |
| Airborne, higher | "climb", one level each | 2 tiles/s | The boat and its shadow | No |

"Descend" lowers an airborne boat one level; from the lowest it comes down onto the water, or onto land, where it stays
until it takes off again (it can't sail on land). "Ascend" from the deep passes up through each level in turn, **3 s a step** (Captain): 9 s from the deep to the air.

**Will flying over buildings work? Yes, and the walls you saw are the reason.** Britain's buildings are statics, each
with a Z and a height in `tiledata` (a wall 20 high, a roof on top of it at its own Z); so are trees, rocks and the
land's own corners. A flying boat at a given altitude is tested the way a classic boat is tested for water
(`CanFit`, every tile of its footprint), against a different question: does anything on that tile reach up into the
hull? A boat whose keel is above the roof's top passes over; one at roof level hits the wall and stops, as a mount
crashes. MORDHUO's swings and arrows already read the world this way (`Ballistics`, the obstacle check), so the data
is known to behave. What needs settling:

- **The step** (Captain: agreed, to try). A "tile" of altitude is **20 Z, one storey** (a wall's height; a person is 16). Z is a
  signed byte and the sea sits at -5, so the sky holds **6 levels** above the water (to Z 115, the boat's own height
  under the 127 ceiling). One storey clears a cottage at level 2, Castle British's main halls (roofs near Z 45-75)
  at level 4-5; some towers and the high mountains don't clear at all.
- **Altitude by sea level, not by the ground below** (agreed). A level is a fixed Z everywhere, so a hill rises into the
  boat's path and stops it like a wall. Following the ground would mean the boat rising and falling on its own over
  every roof, which is what "climb" is for.
- **What collides: the hull only** (Captain): the deck and below; masts and sails pass through. A boat that strikes a wall or hillside **just stops, no damage** (Captain).
- **Pixel-precise altitude on keys:** left for later, as you said. The levels become a target height the boat eases
  toward, so finer control slots in without redoing the rest.
| 11 | Impact | Small | The Explosion spell's effect at the point of contact |
| 16 | Incapacitated | Small | Comes down to the surface and stops, still bobbing. **No list for now** (Captain). If wanted later: a true 30° roll can't be drawn from isometric art, but a screen-space list can (each part and passenger raised or lowered by its distance across the keel) |
| 17 | Repair | Small | "Repair" with 1000 gp in the hold: **full HP after 60 s**, not broken off by damage or sailing, and possible while incapacitated, which is how an incapacitated boat gets going again (Captain) |
| 18 | Plank drop from the air | Medium | Walking off a plank with nothing beneath is a fall (settled above). The half-submerged float is client drawing: the lower half of the body and its gear clipped at the waterline, bobbing with the boats' clock; the corpse likewise |
| 19 | Later | — | Agreed: the water is its own project |

## Proposed order *(each slice built, deployed locally, and tested by the Captain before the next)*

| Slice | Contents | Waits on |
|---|---|---|
| B1 | Riding a classic boat without snapping (the moving platform); the deeds in a chest; the switch | ✅ **Built and tested 2026-11-01, local** (below) |
| B2 | "I have the bridge", horse steering, the quarter-turns; bobbing; coal | **Built 2026-11-01, local** (below) |
| B3 | HP and damage from arrows and spells; incapacitated; repair; sinking | **Built 2026-11-01, local** (below) |
| B4 | Torpedoes (rolling pins), fired from the surface or periscope depth | — |
| B5 | Take off, ascend, climb, descend, the shadow, the plank drop, the float before drowning | — |
| B6 | Dive (two depths), surface, the periscope, per-client visibility | — |

## Still open

Nothing. Every question is settled.

## Progress

### B1 *(built 2026-11-01; local shard and local client; ✅ the Captain: "smooth player movement while on boat in motion/turning is working well")*

Sim `c1ed989`, server `75b7a6b38`, client `1ccbc421f`, GTUO `e8b6214`.

- **Riding without snapping.** It came out simpler than the moving platform first proposed: a classic boat moves by
  whole tiles, so riders keep moving on the tile grid as before, and only the deck's own steps and quarter turns need
  carrying. `BaseBoat` calls `MordhuoMovement.Carry` before moving or turning anyone aboard; a MORDHUO player's state
  goes with the deck (`DeckCarry.Apply` in the sim: the place within the tile, the momentum, and for a turn the
  facing and heading, turned about the boat's centre); the client gets `Protocol.Carried` (0x89) and carries its
  prediction the same way. Observers see the rider snap with the deck, which jumps a tile at a time. The smooth
  glide between steps (B2) will be a drawing offset over the same grid.
- **Bot-tested** (stage take `build-check/boats/ride.take.json`, new stage ops `boat`, `sail`, `rider`): Bruno
  launched a small boat off Britain's docks and stood a little off his tile's centre; 6 tiles north at the slow pace,
  with a walk on deck on the way; a turn about; 15 tiles at the fast pace (4 tiles/s). His place within the tile
  was kept exactly throughout (negated by the turn about, as it should be), and his state was never resynced
  (`MovementController.Resyncs`).
- **Deeds:** all six in the bandages-and-potions chest. **Switch:** `[NewBoats on|off`, `boats.json`, and the
  `[Gtuo` panel's Boats page. Nothing reads it yet: B2 on will.
- **A take's dials:** the ride's setup quieted the town (`DensityFactor` 0, no muggers or fights) and nothing put it
  back, so the Captain's test found no townsfolk; restored by hand (`director.json` back to `{}`), and the take now
  ends with the stage's director reset.

### B2 *(built 2026-11-01; local shard and local client; ✅ the Captain: "tested good, carry on")*

Sim `d763848`, server `1d43c5b0a`, client `fa2877a1a`.

- **The bridge.** "I have the bridge" within 2 tiles of the tillerman (`BridgeRangeTiles`), by anyone who may command
  the boat (ModernUO lets anyone aboard): the tillerman answers, and the speaker's movement input now steers the boat
  while their body stands still (the client is told, so it predicts no walking). "Release bridge" gives it up, as do
  leaving the deck, dying, logging out and `[NewBoats off`; the boat coasts to a stop. A classic command from anyone
  else is stopped while a captain steers.
- **Steering** (`BoatSim`, `BoatController`): horse style, right mouse; run (cursor far, or Shift) for full speed,
  2 tiles/s, half without. 2 s from rest to full, 1 s and a tile to stop, a full circle in 4 s: first guesses for a
  boat's feel, all in `boats.json` and the `[Gtuo` panel's Boats page. The boat's art turns a quarter 10° past the
  45° boundary (`QuarterHysteresisDegrees`), deck and all; if it won't fit, the heading is held at the boundary.
  Into a shore or a pier it just stops.
- **Gliding** (`Protocol.BoatState`): the boat keeps an exact position; the multi steps a tile at a time beneath it.
  Clients draw the boat, its parts and everyone aboard at the exact point, on the clock other players are drawn by,
  so the deck glides and its riders glide with it. Every boat near a player reports itself, so classic boats bob too,
  and where a boat lies within its tile is kept.
- **Bobbing:** 2 px up and down over 3 s, each boat in its own phase, everyone aboard with it. Mobiles that aren't
  MORDHUO-moved (a pet) bob only while standing.
- **Coal:** a new item, the iron-ore pile hued near black (0x19B8, hue 1109), weight 0.1; the cook sells it at 1 gp
  (2,000 in stock); 1,000 in the arena's bandages chest. Every tile sailed under New Boats burns one from the hold,
  classic commands included; none left, the tillerman says so and the boat stops.
- **Bot-tested** (`build-check/boats/bridge.take.json`): the bridge taken; steered south from facing north, a turn
  about and 5 tiles in 4 s; steered east, a quarter turn and 7 tiles in 4 s; released, coasting a tile; coal burnt a
  tile at a time; the captain still on deck, turned with it, never resynced. A first run found boats sailing at about
  3.5 tiles/s: the handling had been worked out at 30 Hz before the 60 Hz rate was set; fixed.
- **Not seen by a bot:** the drawing (the glide, the bob, riders on a moving deck), which is the Captain's eye's.
- **To try:** a deed from the bandages chest, 1000 coal from the same chest into the hold, place at the docks, stand by
  the tillerman, "I have the bridge", steer with the right mouse; "Release bridge".

### After the Captain's first look at B2 *(2026-11-01)*

Server `938b6e956`, client `3ed895d70`.

- **The bob 3x faster** (1 s a swing), and **the art no longer corrupted by it**: the bob was in the Y offset, and
  ClassicUO's draw order reads the signs of X and Y, so a bob swinging across 0 sent every part of the boat two tiles
  deeper and back twice a second, drawing it over what it should be under. It is in the Z offset now, which draws the
  same and leaves the order alone.
- **Where to buy:** every shipwright now sells coal (1 gp) and rolling pins (2 gp) beside the six deeds, and **a
  shipwright stands on the east pier where boats launch** (1470, 1765), kept there at startup. Britain's own
  shipwright, Imogene, is upstairs at the docks (1416, 1754); the cook, Napea, upstairs at (1425, 1717).
- **Second look** (server `4b268e52c`, client `ed4bb9b78`): the tillerman, hold and planks are items of their own,
  which the boat's list of what's aboard left out, so they neither glided nor bobbed; they're in it now. The deck's floor
  boards showed over their neighbours at the bottom of the bob (below rest, a Z offset raises the draw order of a part
  offset east or south): the bob now only rises from rest, 0 to 4 px.
- **Third look** (server `093513f39`, client `c171b5218`):
  - **Spoken orders sail smoothly** under New Boats: forward, back, left, right and the diagonals (relative to the
    facing, without turning, as UO's), slow at 1 tile/s and otherwise 2, "one" exactly a tile, "stop" slows to a
    stop; into a shore, "Ar, we've stopped sir". Refused while a captain has the bridge. Turns stay UO's own.
  - **The ocean showing through the deck:** ClassicUO guesses an offset object's draw order from the offset's
    direction, made for a walker's step; a deck at any angle and any point within its tile reached into the next tile
    east or south, whose ocean drew over it. Every part of a boat, everything aboard and the players on it now sort by
    an explicit tile: their tile on the deck's grid, one further each way the deck is drawn past it.
  - **Torpedoes:** a new item, the rolling pin's art, named "torpedo", stackable, weight 1; shipwrights sell it at
    100 gp in the rolling pin's place. B4 fires these from the hold (the cook's rolling pins stay rolling pins).

### B3 *(built 2026-11-01; local shard; awaiting the Captain's test)*

Server `14816b469` (no client change).

- **The hull:** 390 hits (`MaxHits`: ten torpedoes, each a GM Energy Bolt's average against a player with no Magic
  Resist), kept per boat while the shard runs; **a restart mends every hull** (not saved yet).
- **What strikes it:** arrows, bolts, thrown items and spell missiles from outside the boat that enter its footprint
  below 20 Z above it (`HullTopZ`) strike the hull, not the people aboard; someone in the way before the hull is still
  hit. An arrow does the bow's UO damage before armour, halved as against a player (about 30 from a GM archer); a
  missile its spell's pre-AOS damage, by the caster's Eval Int and Magery against no resist (an Energy Bolt about 39).
  A damaging spell (Magic Arrow, Harm, Fireball, Lightning, Energy Bolt, Explosion, Flame Strike) clicked on an empty
  spot of a deck strikes the boat; one clicked on a person strikes the person. Damage only (no paralyze, poison...).
  Area spells and fields don't reach hulls yet.
- **Crippled** at 195 (`IncapacitatedHits`): no steering, no orders, a drift to a stop, smoke rising from the deck,
  and the tillerman says so. **Sunk** at 0: everyone aboard dies, and the boat, hold and all, is gone.
- **"Repair"** with 1000 gold in the hold (`RepairGold`): a sound hull after 60 s (`RepairMs`), nothing breaks it off,
  crippled or not. **"Damage report"**: the tillerman gives the hull; he also reports hits, every 3 s at most.
- **Bot-tested** (`build-check/boats/hull.take.json`, `hull-ebolt.take.json`): from one boat into another 14 tiles off,
  arrows about 30 a hit (390 to 208 in six), sunk before the 18th; Energy Bolts 390 to 15 in ten (about 37.5 each),
  crippled between the fifth and sixth. Not bot-tested: "repair" and "damage report".
- **Found on the way:** an arrow left floating on the water keeps a boat from being placed over it (UO's own rule).

### B4 *(written 2026-11-03; compiles, not yet run: the local shard was up, so nothing is deployed or tested)*

`Mordhuo/Boats/MordhuoTorpedoes.cs` (server only; the sim and client are unchanged, it sends the arrows' `0x83` and `0x84` packets).

- **Orders:** "fire tube 1" to "fire tube 4", "fire tubes 1 and 2" (any two), by anyone who may command the boat. Tubes 1 and 2
  fire from the bow, 3 and 4 from the stern, each at its own side of the keel. Each takes one Torpedo from the hold; none
  there, or 2 already in the water: the tillerman says so. A crippled boat's tubes don't answer.
- **The run:** 3 tiles/s (`TorpedoSpeedTilesPerSecond`), 10 tiles (`TorpedoRangeTiles`), at the waterline, drawn with the
  rolling pin's art. Stopped by land or a pier above the water. The first hull it meets (never its own boat's) takes 39
  (`TorpedoDamage`) with the Explosion effect; at the range it fades. New settings are in `boats.json`.
- **Not yet:** surfacing a submerged boat on a hit (B6), airborne boats being untouchable (B5), firing from periscope depth
  only (B6). Not bot-tested; to try: a boat with torpedoes in the hold, "fire tube 1" at another boat 5 tiles off.

*Same day:* torpedo range 40 tiles; the pin turned a further 45° on the client (`MordhuoProjectiles.AngleOffset`: its art
lies along a diagonal, the flight angle assumes flat art), the Captain: "torp angles look good".

### B5a *(built 2026-11-03; local shard; awaiting the Captain's test)*

Flight (`BoatController.Flight.cs`, server only). **Not yet:** the shadow below, the plank drop and the half-submerged float.

- **Orders:** "take off" (from the water or the ground), "ascend" and "climb" (a level up, orders add up), "descend" (a level
  down). Levels stand 20 Z apart above the sea (`WaterZ` -5, `LevelZ`, `MaxLevels` 6, to Z 115), 3 s a level (`LevelMs`): the
  multi and everyone aboard move one Z at a time. From the lowest level it comes down onto the water, or onto land where
  something stops it: then it is **aground** and goes nowhere until it takes off.
- **Collision:** airborne, `BaseBoat.CanFit` asks `MordhuoBoats.TryAirFit` instead of looking for water: nothing impassable
  or surface (statics, other boats' parts) may stand between the keel and 20 Z above it on any footprint tile, nor the land
  above the keel. Hull only: masts and sails pass. Rising into something stops there ("something's in our way").
- **Fuel** 2 coal a tile airborne. **Torpedoes** can't be fired airborne or aground; ones in the water pass beneath an airborne
  hull (it's above their depth).
- **To try:** "take off" beside the tillerman, steer with the bridge, "climb" a few times, fly over the docks and a roof,
  "descend" over land.

*After the Captain's first flight* *("flying feels good, ascent/descent is smooth"; a handful of townsfolk were joined to the
ship, moving where he moved, and walking into the water):* the boat carried **every mobile in its footprint whatever its
height** (ModernUO tests items' Z against the deck, mobiles' not), so people on the ground below a flying boat were dragged
along. Fixed in `BaseBoat`'s moving-entities enumerator: a mobile counts as aboard only at the deck's Z or above (2 Z of give).

### B5b *(built 2026-11-03; local shard and local client; awaiting the Captain's test)*

- **The shadow** (client only, `MordhuoBoats.CastShadow`, `MordhuoBoatShadow`): while the boat is 6 Z or more off the sea, a flat
  dark diamond (30 % black) lies on the highest surface straight below each tile of its footprint (the sea, a beach, a roof),
  following the boat's drawn position. (A square per tile, not the jump's soft oval.)
- **The plank drop:** walking off a flying boat's deck or plank onto open sea is now a legal step on both sides (the host's walk
  rules refuse water): `MordhuoBoats.AirDrop` on the server, the same on the client's step check, so prediction agrees. The
  player lands at the sea's level at once (no fall animation yet). `BoatController.Flight` then sees who went over the
  side: onto **another boat's deck**, nothing; into **the sea**, "You fall into the sea!" and death 2 s later unless they're on
  a boat by then; onto **land**, a fixed 50 damage ("You land hard!": with 50 or fewer hits left it kills), none if the boat was at
  its lowest level. **Not yet:** the half-submerged float of the body and corpse, a fall animation, the drop from a plank onto land
  from a height (that already worked as a UO step, now with the damage).

*Found in testing* *(Captain, 2026-11-03: logged out on a boat, moved it with another character, logged back in "miles outside
town"; the other character came back dead)*: a player who logs out is taken off the map and kept at a fixed `LogoutLocation`,
a point and not "the boat", so a boat that moves afterwards leaves them behind (classic boats too). Fixed (`MordhuoBoats`,
`CarryOffline`/`RotateOffline`, hooked in `BaseBoat.Teleport` and `SetFacing`): a registry of players logged out on a deck
(from the logout event, rebuilt once at server start) has that point carried and turned with the deck, rising with it too. If
the boat sinks, they learn it at their next login: "Your ship went down while you were away" and they die. **Not covered:**
a boat dry-docked or deleted other ways while someone sleeps aboard; characters already stranded stay where they are.

*After the Captain tested the plank drop* *("works over docks, but instant teleports from plank height to ground"; "over water, char
appears on water only while holding right-click, on release it snaps back")*:

- **A visible fall** (client, `MordhuoJumps.FallOffset`): a drop of 5 Z or more in a frame with no move over 2 tiles (any
  mobile, any ledge) is drawn falling to the ground it already stands on: raised by the drop's height (4 px a Z), coming down
  with gravity's squared curve over 90 ms x the square root of the drop in Z (20 Z about 0.4 s), over the jump's shadow.
- **The water step** was refused by the server's *application* of the step (`MovementController.ApplyStep` uses the engine's
  `Mobile.Move`, which refuses sea), though the shared sim had accepted it: the client predicted a body on the water, the server
  never moved it, and a release resynced it back. `MordhuoBoats.AirStep` now makes that move.
- **The plank can only be hopped onto from the water** (`Plank.OnDoubleClick`, `MordhuoBoats.TooHigh`): a boat in the air, or
  aground above the sea, answers "The plank is too high to reach."
- **Fall damage 75% less**: 12.5 (`FallDamage`, rounded up to 13), was 50.

*After the Captain's drowning* *("plank drop into water works, death occurs, but ghost stuck in water; corpse bobbing not coded")*:

- **The ghost** is carried to the nearest dry ground a person can stand on (`MordhuoBoats.NearestLand`, rings outward to 150 tiles)
  a quarter second after the drowning: "Your spirit is drawn to the nearest shore." The corpse stays where it fell.
- **The float** (client, `MordhuoFloat`): a human body (not mounted) or any corpse at or below sea level on open sea (not under
  a boat's parts) is drawn half submerged: the sprite's layers cut at a waterline (26 px above the feet standing, 9 lying), the
  rest of the body gone, riding a +/-2 px swell every 1.5 s, each in its own phase; no shadow. Applied to the living during
  their 2 s in the water and to the corpse for good. Sea creatures are untouched (not human bodies).

### B6 *(built 2026-11-03; local shard and local client; awaiting the Captain's test)*

Diving is a **state, not a depth in Z**: the hull stays at the sea's Z (a boat drawn under the ocean tile would be hidden by
it, and the open ocean has no floor to sink to). Server `BoatController.Dive.cs`, client `MordhuoBoats.cs`.

- **Orders** *(the Captain's ladder, 2026-11-03)*, 3 s a level (`LevelMs`): "dive" is one level down (surface to periscope
  depth, again to deep); "periscope depth" goes to depth 1 from the surface or from deep; "surface" returns from either depth;
  "ascend" (or "climb") is one level up (deep to depth 1, depth 1 to the surface, the surface into the air, then a level each
  in the air); "descend" one level down (in the air; under the water it dives one). **"Take off" is refused when submerged**
  ("we can't take off while we're under"), and works from the surface. **"Lower periscope" / "raise periscope"** hide and show
  the periscope, at periscope depth only (settled there); anywhere else the tillerman retorts (on the surface, too deep,
  let her settle); a periscope always comes up again when the boat next reaches that depth. Dives only in **open ocean** (water land, no statics: harbours, shallows and piers refuse, "the water's too shallow here"); a
  submerged boat can only move where its whole footprint stays over open ocean.
- **Out of sight:** once at periscope depth or deeper (and not on its way up) the boat, its parts and all aboard are hidden from
  everyone **not aboard** (`MordhuoBoats.HiddenFrom` from `PlayerMobile.CanSee`; staff see all): those who lose sight of it are
  sent its removal, and those who regain it its info. At periscope depth a **periscope** (`PeriscopePart`: pole 0x01F3 with the
  spyglass 0x14F5 on it) stands on the boat for everyone, carried with the deck like any item on it; deep, none. A periscope
  found after a restart deletes itself.
- **Crew's view:** `BoatState`'s flags carry the depth the boat is heading for (`Protocol.BoatDepthShift`); the client eases
  the boat, its parts and fittings to 0.7 (periscope) or 1.0 (deep) of a 65 % fade over a level's time.
- **Handling:** 1 tile/s submerged (`SubmergedTopSpeedTilesPerSecond`), coal 2 a tile (as airborne). **Torpedoes:** can be fired
  from the surface or periscope depth, not deep ("the tubes won't fire this deep"); a boat at periscope depth is struck by a
  torpedo and forced to the surface, a deep one is safe; arrows and spells can't hit a boat that is under.
- **Crippled** (item 16): a boat crippled in the air starts down, one under starts up, to lie on the surface.
- **Not yet:** a splash on diving; the periscope isn't hit by anything; the crew's "outline" is the dimmed boat itself.

*Found in testing* *(Captain: after a relog on a flying boat "descend" wouldn't work, the tillerman thinking it was at sea level)*: a
flight lives in the boat's controller, which is not saved, while the boat's Z is. A new controller (after a restart) now infers
its state from that Z (`InferAltitude`): above the sea it is hovering, or aground if there is nothing below to sink into.
Dives are not saved either: a boat is on the surface after a restart.

*B6 follow-ups* *(Captain, 2026-11-03)*:
- **Torpedoes weren't seen by a client farther than 18 tiles from the launch** (the packets went to clients in range of the torpedo's
  *start*; a run is 40 tiles): they now go to everyone within the run's length plus 24 tiles of the launch point. The client's
  flight cap went from 10 to 30 s (40 tiles take 13 s).
- **The spyglass faces aft:** only two arts exist, wide end at the screen's bottom left (0x14F5) and bottom right (0x14F6): 0x14F5
  for a boat facing north or east, 0x14F6 for south or west (exact aft for north and west, the nearer for the other two); a turn
  of the boat changes it.
- **Hidden from the moment periscope depth is reached until the surface is** (it showed to everyone during the climb from deep,
  at the order's start): rising 2 to 1 stays hidden, rising 1 to 0 reveals on arrival.
- **"Surface" in the air** brings the boat down to the water ("Aye, down to the water!"); aground, "we're aground".

*More B6 follow-ups* *(Captain, 2026-11-03)*:
- **The spyglass faces the bow:** the client draws it turned (`MordhuoBoats.GlassAngle`, in `ItemView`) so its wide end points
  along the boat's heading for all four, from the boat's multi graphic (north, east, south, west are consecutive); the server
  always makes it 0x14F5.
- **A lowered periscope stays lowered** until raised, or until the boat surfaces: rising from deep to periscope depth no longer
  puts it up.
- **Bobbing rides the waves** *(Captain: "link boat bobbing to wave height ... each client shows entirely different waves,
  which is fine")*: a boat's rise and fall is the sea's height under its centre as **that client** draws it
  (`MordhuoWater.HeightPx`: the same field and the same calm toward the coast, so boats move less in harbours), 80 % of it
  (`WaveFollow`) and at most 14 px either way (`WaveBobMaxPx`), in the Z offset as before; the passengers and fittings go with it.
  With the waves off the old 2 px swing returns. Each client's sea is its own, so two players see the same boat ride different
  waves: the shared wave clock WATER.md planned is what would make them agree. The bob can now go **below** rest; it couldn't
  before (a negative offset reordered the deck's parts), but the parts sort by explicit tile now. If a part shows through, that
  is where to look. **Not yet:** pitch from bow and stern samples.

- **Torpedo damage raised 300 %** *(Captain, 2026-11-03: "increase torpedo damage 300%")*: `TorpedoDamage` 156, four times the 39
  first set (read as +300 %, not x3; say so if x3, 117, was meant). Against the 390-hit hull, **two torpedoes cripple** (234, then 78
  left, under the 195 line) and **three sink** it, where the plan had five and ten.

### After the two-client check *(Captain, 2026-11-03: "depth 2 to 1 transition no longer reveals boat, ok")*

- **Hull damage survives a restart:** `Saves/Mordhuo/boat-hulls.json`, written at each world save for hurt boats only (the boat's own
  save knows nothing of New Boats), read at start; a sunk or deleted boat's entry is dropped.
- **"Damage control"** is an alias of "repair", and **repairs eat wooden planks** (boards) instead of gold: `RepairPlanks` 50 from the
  hold. None, or too few: "there be no planks in the hold to mend her with" / "damage control wants 50 wooden planks in the hold, and
  we've but N". Every boat that exists when the shard first starts with this gets `GrantPlanks` (100) boards in its hold, once per world
  (`Saves/Mordhuo/boat-planks-granted.flag`, only written if boats were found); shipwrights sell boards (3 gp).
- **Torpedoes on land:** an explosion where a torpedo meets land does `SplashDamage` (100) to everyone alive within
  `SplashRadiusTiles` (5) of the tile, the firer's boat's people too; a torpedo that strikes a hull splashes no one, so those aboard
  the hull are not hurt.
- **Pitch** (client): each part of the boat and each rider is raised or lowered by where it stands along the keel, from the sea's height
  at the bow less the stern's over the hull's length (`PitchMaxPx` 6 at either end), on top of the bob at the middle. Roll is not done.

*Found while filming the siege demo* *(Captain, 2026-11-03)*:
- **The spyglass was never turned for anyone outside the boat.** Its rotation looked the boat up through the boat's state, which a viewer
  outside never gets for a boat that is under; so every spyglass drew the same way whatever its boat faced, which is why "flip it" never
  seemed to work. The heading is now in the spyglass's own Amount (256 + north 0, east 1, south 2, west 3), and the art is turned from that,
  its lens (the wide end) to the bow.
- **Crew on a moving deck jumped a tile ahead of it twice a second, in the direction of travel, as seen by other clients.** A rider was drawn at
  its own render tick, the deck's tile looked up at the boat's, a few ticks apart; at every tile the boat crossed, those ticks put the rider one
  tile ahead of the deck. Riders aboard now use the boat's render tick for both.
- **Open:** a rough sea (the water's randomizer takes its amplitude up to 2.2) can swallow a hull whole, planks and hold still showing, in
  the camera's footage; the filming sea is calmed (`AmplitudeScale` 0.6, no randomizer). The cause, a crest drawn over the hull, is not fixed.
- **A camera, or any viewer, standing on a deck counts as crew:** the boat is never hidden from it. Keep a filming camera off every deck.

- **"Help"** *(Captain, 2026-11-03)*: aboard a boat, "help" (or "boat help", "commands") has the tillerman say he'll tell and list every order he
  answers to in the speaker's journal: sailing, the helm, the air, the deep, torpedoes, the hull and coal (`MordhuoBoats.HelpLines`).

- **Purple potions from a flying deck** *(found filming the siege, 2026-11-03)*: a potion used aboard a boat in the air could be
  thrown nowhere: the game's line of sight runs from the eye through the boat's own deck, every point below was refused, and the fuse
  went off in the thrower's hands. `MordhuoBoats.InThrowSight` (the potion's `ThrowTarget`) now draws the line from just under the keel
  for anything below an airborne hull. **Not proven enough**: probing the game's ground line of sight found it refusing many plain
  street points even from a townsperson standing in the street (3 of 4 refused at 3-4 tiles), and from 4 Z under a hovering hull
  over the bank every point refused (the bank's walls and roof edge, likely). Needs a look at `Map.LineOfSight` against land targets
  before players rely on throwing from the air. The siege's potions are thrown by the stage (`throw` op) with the game's own arc and
  blast, past the check.
- **Melee reaches a flying boat** *(Captain, 2026-11-03, for later)*: troops on the ground hit the crew of a boat flying over with
  melee, despite the height. Melee reach needs a Z limit (as arrows and the flight's levels have).

## Where we stopped *(2026-11-01, ~13:00 Pacific; resume Tuesday)*

- **Built, local only** (nothing on the droplet, nothing pushed): B1 and B2 tested by the Captain; spoken orders, the
  shipwright, the art fixes tested; **B3 (hulls) built and bot-tested, awaiting the Captain's test**.
- **Next:** B4 torpedoes ("fire tube 1/2/3/4", "fire tubes 1 and 2", "fire tubes 3 and 4": a Torpedo from the hold
  each, 3 tiles/s, 10 tiles, at the waterline, at most 2 in the water per boat, 39 a hit with the Explosion effect,
  fired from the surface or periscope depth; a hit at periscope depth surfaces the boat). Then B5 (take off, ascend,
  climb, descend, the shadow, the plank drop) and B6 (dive to two depths, surface, the periscope, per-client
  visibility).
- **Loose ends:** hull hits aren't saved over a restart; area spells and fields don't reach hulls; coal per tile is 2
  airborne or submerged once those exist (B5, B6). Aldric's 18 rolling pins in his hold are now torpedoes.
- **Test tooling** (local, `stagecraft/tools/stage/server/Stage.cs`, not in git): ops `boat`, `sail`, `rider`, `boatpos`,
  `holdswap`; takes in `build-check/boats/`. Every take quiets the town and ends with the director reset; a take that
  aborts leaves it quiet, so check `Distribution/GTUO/director.json` is `{}` afterwards.
