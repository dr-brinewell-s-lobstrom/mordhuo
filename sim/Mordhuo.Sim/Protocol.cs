namespace Mordhuo.Sim;

/// <summary>
///     The MORDHUO wire protocol: one variable-length packet, 0xFC, unused by ClassicUO and ModernUO,
///     with a sub-opcode byte. Layout after the standard [id][u16 length] header is
///     [u8 sub][payload], all integers big-endian like the rest of the UO protocol. MORDHUO.md
///     Phase 1, 1.5.
/// </summary>
public static class Protocol
{
    public const byte PacketId = 0xFC;
    public const ushort Version = 6;

    /// <summary>Client → server: [u16 version]. Asks for the new movement model.</summary>
    public const byte Hello = 0x00;

    /// <summary>
    ///     Client → server: [u16 seq][i16 dirX][i16 dirY][u8 flags: bit0 run, bit1 face aim, bit2 crouch,
    ///     bit3 attacking, bit4 jump, bit5 aim on a body]
    ///     [i16 aimX][i16 aimY][u16 aim distance, 1/256 tile][i8 aim z: the world Z of the aim point, a
    ///     body's feet or the surface under the cursor]. One per client tick. The distance and the aim z
    ///     are later additions: a server reads each only when present.
    /// </summary>
    public const byte MoveInput = 0x01;

    /// <summary>
    ///     Client → server: [u8 attack type], then appended [i8 side: a rider's strike flank, -1 left,
    ///     1 right, 0 none, chosen at the click]. War mode only; see AttackStrike etc.
    /// </summary>
    public const byte AttackPress = 0x02;

    /// <summary>Client → server: no payload. The attack button went up: fires a charging strike.</summary>
    public const byte AttackRelease = 0x03;

    /// <summary>
    ///     Client → server: no payload (Q). Aborts an attack still winding up or charging: the windup
    ///     plays back to stance, and no new attack starts until it has.
    /// </summary>
    public const byte AttackFeint = 0x04;

    /// <summary>
    ///     Client → server: no payload (a right-button tap in war mode). Opens a parry window toward
    ///     the aim; a windup or charge in progress is feinted into it.
    /// </summary>
    public const byte AttackParry = 0x05;

    /// <summary>
    ///     Client → server: [u8 1 R pressed, 0 R let go] (war mode). With a shield that can hold a
    ///     block, holding R raises it; once locked up it stays until R is pressed again. Otherwise
    ///     a press throws: a buckler first, then the weapon.
    /// </summary>
    public const byte ShieldBlock = 0x06;

    /// <summary>Client → server: no payload (G). Drops the item in hand, weapon first, then shield.</summary>
    public const byte DropHeld = 0x07;

    /// <summary>Client → server: — (F: couch the lance on a galloping mount, or lift it).</summary>
    public const byte Couch = 0x08;

    /// <summary>
    ///     Client → server: no payload (F on foot, war or peace mode; F in the saddle is Couch).
    ///     A shove toward the aim: whoever it reaches goes down. Added within protocol 6: an older
    ///     server ignores it.
    /// </summary>
    public const byte Shove = 0x09;

    /// <summary>
    ///     Client → server: u32 item serial (E on an item in one's own pack). Equips it, what held its slot (or
    ///     the hands it needs) going into the pack where it lay. Added within protocol 6: an older server ignores it.
    /// </summary>
    public const byte Equip = 0x0A;

    public const byte AttackStrike = 0;
    public const byte AttackStab = 1;
    public const byte AttackOverhead = 2;

    /// <summary>
    ///     Server → client: [u32 serial][u8 group, 0xFF = end][u8 first frame][u8 last frame]
    ///     [u16 duration ms][u8 flags: bit0 slows movement, bit1 end-aligned, bit2 holds facing on
    ///     the aim], then appended [u8 aim mode][u16 turn cap, degrees a second][i16 aim x][i16 aim y]
    ///     (AimFree and the rest)[u16 mount body: for ActionMount, the creature body whose frames to draw,
    ///     0 for the mount's own][i8 rider turn: octants the rider is drawn turned from the mount's facing,
    ///     clockwise positive (a mounted side strike)][u8 fall height in pixels][u16 fall ms: the body is
    ///     drawn dropping from that height to the ground over that time, knocked from the saddle; with
    ///     the height's top bit set, a hop up to that height and back over that time]. Plays the frames of an animation group over the duration (backwards when
    ///     first > last), then holds the last until the next Action for that mobile. Evenly spread
    ///     by default; end-aligned puts the first frame at the start and the last exactly at the end
    ///     (a windup arriving at its pose). Each phase of an attack, parry or flinch is one Action.
    /// </summary>
    public const byte Action = 0x82;

    /// <summary>
    ///     Server → client: [u32 id][u16 item graphic][u16 hue][i64 x][i64 y][i32 height][i32 vx]
    ///     [i32 vy][i32 vz][i32 gravity][u8 bounces][u16 restitution ‰][u16 friction ‰], then appended
    ///     [u8 flags: ProjectileOriented, ProjectileStops][i8 ground z: the world Z its height counts from]
    ///     [u32 stop, 1/256 tick][i64 x][i64 y][i32 height]. A thrown
    ///     or dropped item: all in 1/2^20 tile, velocities per tick, gravity per tick². Each tick
    ///     the server moves it by its velocity, then takes gravity off vz; reaching the ground with
    ///     bounces left and enough speed, vz flips to -vz × restitution and the horizontal velocity
    ///     keeps friction of itself. The client draws the same path until ProjectileEnd. With
    ///     ProjectileStops, there is no ground plane: the server has followed the path through the world
    ///     (Ballistics) and it stops at that time and point unless a body or block ends it first. The
    ///     same id sent again restarts the flight from the new numbers (an arrow falling off a wall).
    /// </summary>
    public const byte Projectile = 0x83;

    /// <summary>BoatState flags: the depth the boat is heading for (0 surface, 1 periscope, 2 deep) sits in the bits above BoatCaptained.</summary>
    public const int BoatDepthShift = 1;

    /// <summary>Drawn turned along its flight (an arrow), not upright.</summary>
    public const byte ProjectileOriented = 0x01;

    /// <summary>The stop is set: no ground plane, the server's world decides where it stops.</summary>
    public const byte ProjectileStops = 0x02;

    /// <summary>
    ///     Server → client: [u32 id][i64 x][i64 y][u8 reason: 0 ground, 1 wall, 2 body, 3 blocked], then
    ///     appended [i32 height, 1/2^20 tile above its ground z].
    /// </summary>
    public const byte ProjectileEnd = 0x84;

    /// <summary>
    ///     ProjectileEnd reasons: it reached the ground, a wall, a body, a block, ran out of reach (fades
    ///     out along its path), or dissipated where it stopped (a spell against a wall: fades out there).
    /// </summary>
    public const byte EndGround = 0;

    public const byte EndWall = 1;

    public const byte EndBody = 2;

    public const byte EndBlocked = 3;

    public const byte EndExpired = 4;

    public const byte EndDissipated = 5;

    /// <summary>
    ///     An animated effect at an exact point (S→C): u16 graphic, u16 hue, i64 x, i64 y (1/2^20 tile),
    ///     i8 z, u8 duration (UO effect frames of 50 ms), u8 speed. Drawn centred on the point, unlike
    ///     UO's location effects, which stand on their tile (a spell cast at an empty spot).
    /// </summary>
    public const byte Effect = 0x85;

    /// <summary>
    ///     Server → client, to a player who asked for weapon trails ([WeaponTrails on): each tick, the blades
    ///     of the attacks releasing in range, exactly as the hit check placed them that tick. [u32 server
    ///     tick][u8 count], then count entries of ZoneEntryLength: [u32 serial][u32 x][u32 y] (1/4096 tile,
    ///     as ObserverBatch)[i8 z][u16 aim angle, 1/65536 of a turn from east toward south][i16 lo][i16 hi]
    ///     (the angles the blade covers about the aim, 1/10000 radian, positive to the attacker's right)
    ///     [u16 blade reach, 1/1000 tile, to its tip][u16 release progress, 1/65535][u8 attack type][u8
    ///     ZoneLive | ZoneContact]. A strike's entry is the stretch swept since the last tick; a stab's
    ///     and an overhead's, the whole arc at that tick's reach.
    /// </summary>
    public const byte Zones = 0x87;

    /// <summary>
    ///     Server → client, to the other MORDHUO players who can see the jumper, when a jump takes off:
    ///     [u32 serial][u32 server tick of the take-off][u8 ticks in the air]. Its progress at a tick T is
    ///     (T - take-off + 1) / air ticks, as the jumper's own state counts it; the client draws the height.
    ///     The jumper's own client has it from its snapshots. Added within protocol 6: an older client ignores it.
    /// </summary>
    public const byte Jump = 0x88;

    /// <summary>
    ///     Server → client, to the player alone, when a moving deck (a boat) carries them: [u32 serial][i16 dx]
    ///     [i16 dy][i8 dz][u8 quarter turns clockwise][u16 pivot x][u16 pivot y]. The client applies DeckCarry.Apply to
    ///     its prediction, as the server did to its state, at once: the snapshots that follow already hold it, and
    ///     those before it don't. Added within protocol 6: an older client ignores it and is pulled along by the
    ///     snapshots instead.
    /// </summary>
    public const byte Carried = 0x89;

    /// <summary>
    ///     Server → client, to MORDHUO players near a boat under New Boats: [u32 boat serial][u32 server tick]
    ///     [i64 x][i64 y] (the exact point of the boat's centre, 1/2^20 tile)[i8 z][u16 tile x][u16 tile y] (the
    ///     multi's tile when this was sent)[u8 flags][u8 n][n x u32 serials aboard, the boat's parts and anyone on
    ///     deck]. Every tick while it moves or turns, once a second at rest. The client draws the boat, its parts and
    ///     those aboard at the exact point, interpolated on the clock it draws other players with. Added within
    ///     protocol 6: an older client sees the boat step a tile at a time.
    /// </summary>
    public const byte BoatState = 0x8A;

    /// <summary>Boat state flags: under a captain.</summary>
    public const byte BoatCaptained = 0x01;

    /// <summary>
    ///     Server → client, to a captain: [u32 boat serial, 0 when released]. While on the bridge the player's own
    ///     movement input steers the boat (the server keeps their body still), so the client predicts no walking.
    /// </summary>
    public const byte Bridge = 0x8B;

    public const int ZoneEntryLength = 4 + 4 + 4 + 1 + 2 + 2 + 2 + 2 + 2 + 1 + 1;

    /// <summary>The blade can hit on this tick (an overhead outside its hitting span is drawn but not live).</summary>
    public const byte ZoneLive = 0x01;

    /// <summary>The blade met a body on this tick.</summary>
    public const byte ZoneContact = 0x02;

    /// <summary>
    ///     Zone types besides the attacks, held while they last rather than swept: a couched point's corridor
    ///     (aim the mount's heading, lo and hi its half-width either side in 1/10000 tile, reach its length;
    ///     ZoneLive while fast enough to strike) and a war-mode rider's trample reach (aim the motion, lo and hi
    ///     the contact distance either side, reach how far ahead it looks this tick). Captain, 2026-10-28.
    /// </summary>
    public const byte ZoneCouch = 0x10;

    public const byte ZoneTrample = 0x11;

    public const byte ActionEnd = 0xFF;
    public const byte ActionSlows = 0x01;
    public const byte ActionEndAligned = 0x02;
    public const byte ActionFacesAim = 0x04;

    /// <summary>While the action shows, the mobile can't move (a stun): clients don't predict movement.</summary>
    public const byte ActionRoots = 0x08;

    /// <summary>The frames are the mount's, not the rider's (a horse rearing); the rider's pose is untouched.</summary>
    public const byte ActionMount = 0x10;

    /// <summary>The rider holds a couched lance: the mount turns slower (MovementInput.Couched).</summary>
    public const byte ActionCouched = 0x20;

    /// <summary>
    ///     Lying on the ground (a knockdown's fall, held until the rise): not a solid body while this
    ///     action shows, so others walk over it. Added within protocol 6: an older client keeps the body
    ///     solid and is corrected by the server.
    /// </summary>
    public const byte ActionDowned = 0x40;

    /// <summary>
    ///     Action aim modes, for the owner's prediction: the aim follows the cursor; it turns toward
    ///     the cursor from the given aim at no more than the turn cap (a windup, AimTurn); or it is
    ///     held on the given aim (a release).
    /// </summary>
    public const byte AimFree = 0;

    public const byte AimTurnCapped = 1;
    public const byte AimLocked = 2;

    /// <summary>
    ///     Server → client: [u16 version][u8 ticks/s][u8 n][n × i32 MovementParams]
    ///     [i64 x][i64 y][i8 z][u8 facing][u32 server tick]. Movement model is on for this client.
    /// </summary>
    public const byte Welcome = 0x80;

    /// <summary>
    ///     Server → client: [u32 serial][u8 flags: bit0 teleport, bit1 moving (has movement input),
    ///     bit2 crouch][u16 ack seq][u32 server tick]
    ///     [i64 x][i64 y][i8 z][i32 vx][i32 vy][u8 facing], then appended [u8 jump ticks left][u8 jump
    ///     cooldown][i16 jump length, ticks][i16 0] (the retired dodge's place)[u16 heading][u8 has heading]
    ///     [u8 crash ticks]. Ack seq is the last input applied
    ///     (owner only; 0 for other mobiles). Since protocol 6 the owner's own; other mobiles come in
    ///     ObserverBatch, unless the server runs without batches.
    /// </summary>
    public const byte Snapshot = 0x81;

    /// <summary>
    ///     Server → client, at most one a tick: the other MORDHUO-moved mobiles in range that are due an
    ///     update. [u32 server tick][u8 far cadence, ticks][u16 count], then count entries of
    ///     BatchEntryLength: [u32 serial][u8 flags: bits 0-2 the snapshot flags, bits 3-5 facing,
    ///     bit 6 far (sent every far-cadence ticks, not every tick), bit 7 slow (an NPC, sent every
    ///     SlowEveryTicks times that)][u32 x][u32 y][i8 z][i16 vx][i16 vy],
    ///     positions in 1/4096 tile (Fixed ≫ BatchShift), velocities in 1/4096 tile per tick. A mobile
    ///     standing still is not repeated: only on a change, or as a heartbeat (well under a second and
    ///     a half), so a gap is not a loss.
    /// </summary>
    public const byte ObserverBatch = 0x86;

    public const int BatchHeaderLength = 3 + 1 + 4 + 1 + 2;
    public const int BatchEntryLength = 4 + 1 + 4 + 4 + 1 + 2 + 2;
    public const int BatchShift = 8;
    public const byte BatchFacingShift = 3;
    public const byte BatchFar = 0x40;

    /// <summary>An NPC's entry (smooth NPCs): sent a SlowEveryTicks'th as often as a player's at its range.</summary>
    public const byte BatchSlow = 0x80;

    public const int SlowEveryTicks = 3;

    // MoveInput flags.
    public const byte FlagRun = 0x01;
    public const byte FlagFaceAim = 0x02;
    public const byte FlagCrouch = 0x04;
    public const byte FlagAttacking = 0x08;
    /// <summary>Take off (Space). The retired dodge's bit: a client from before the jump asked for a dodge with it.</summary>
    public const byte FlagJump = 0x10;

    /// <summary>The aim points at a body (the mobile under the cursor), not the ground: shots go for centre mass.</summary>
    public const byte FlagAimBody = 0x20;

    // Snapshot flags.
    public const byte FlagTeleport = 0x01;
    public const byte FlagMoving = 0x02;
    public const byte FlagCrouching = 0x04;
}
