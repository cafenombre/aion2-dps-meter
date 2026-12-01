namespace AionMeter.Core.Events;

/// <summary>Quality flags of a single hit, normalised from whatever the wire format uses.</summary>
[Flags]
public enum HitFlags : ushort
{
    None = 0,
    Critical = 1 << 0,
    Back = 1 << 1,
    Front = 1 << 2,
    Perfect = 1 << 3,
    Heavy = 1 << 4,      // "Smite" in AionFlex terms
    Multi = 1 << 5,
    Block = 1 << 6,
    Parry = 1 << 7,
    Endure = 1 << 8,     // Iron Wall
    Evade = 1 << 9,
    Dot = 1 << 10,
    Restore = 1 << 11,
    Double = 1 << 12,
}

public enum GameClass : byte
{
    Unknown = 0,
    Gladiator,
    Templar,
    Ranger,
    Assassin,
    Sorcerer,
    Elementalist,
    Cleric,
    Chanter,
    Brawler,
}

/// <summary>Everything the combat engine consumes. Time is Unix milliseconds taken from the packet capture.</summary>
public abstract record GameEvent(long TimeMs);

/// <param name="Damage">Total damage of the record, additional hits included.</param>
/// <param name="HitCount">1 + number of additional hits carried by the record.</param>
/// <param name="PowerScalar">The actor's damage multiplier in 1/100 % (players 16000–22000, mobs 10000); 0 if absent.
/// Summons inherit their owner's value, which lets unannounced summons be merged into the right player.</param>
public sealed record DamageEvent(
    long TimeMs,
    uint SourceId,
    uint TargetId,
    int SkillCode,
    long Damage,
    HitFlags Flags,
    int HitCount = 1,
    int PowerScalar = 0) : GameEvent(TimeMs);

public sealed record HealEvent(long TimeMs, uint SourceId, uint TargetId, int SkillCode, long Amount, HitFlags Flags) : GameEvent(TimeMs);

/// <summary>The local player's own character.</summary>
/// <param name="CombatPower">The character's combat power (CP) as the game shows it; 0 when the record did not carry it.</param>
public sealed record SelfIdentifiedEvent(long TimeMs, uint ActorId, string Name, int ServerId, GameClass Class, int Level = 0,
    long CombatPower = 0) : GameEvent(TimeMs);

/// <summary>One member of the party roster: the only place the server gives other players' gear score and combat power.</summary>
/// <param name="GearScore">Equipment item level ("GS"); 0 when it did not read.</param>
/// <param name="CombatPower">Combat power ("CP"), as on the character sheet.</param>
public sealed record PartyMemberInfo(string Name, int ServerId, int Level, int GearScore, long CombatPower, GameClass Class);

/// <summary>
/// The party roster (<c>02 97</c>), sent whenever the party changes. Members are named, not identified by entity id:
/// the meter joins them to the players it sees by name.
/// </summary>
public sealed record PartyRosterEvent(long TimeMs, IReadOnlyList<PartyMemberInfo> Members) : GameEvent(TimeMs);

public sealed record PlayerSeenEvent(long TimeMs, uint ActorId, string Name, int ServerId, GameClass Class) : GameEvent(TimeMs);

/// <param name="Name">Display name when not resolvable from the NPC tables (demo / tests).</param>
/// <param name="X">Position where it came into view (0 when unknown); Y, Z likewise.</param>
public sealed record NpcSeenEvent(long TimeMs, uint ActorId, int NpcCode, long MaxHp = 0, string? Name = null,
    float X = 0, float Y = 0, float Z = 0) : GameEvent(TimeMs);

/// <summary>
/// A pet / spirit / totem / skill entity. Owner is known by id, only by the character name it carries, or not at all
/// (both empty) — it is still never a player.
/// </summary>
public sealed record SummonSeenEvent(long TimeMs, uint ActorId, uint OwnerId, string? OwnerName, int NpcCode) : GameEvent(TimeMs);

/// <summary>HP update. <paramref name="MaxHp"/> is 0 when the packet does not carry it. <paramref name="IsNpc"/> is
/// true when the record itself says the entity is an NPC; otherwise it may be a player and only updates known NPCs.</summary>
public sealed record NpcHpEvent(long TimeMs, uint ActorId, long CurrentHp, long MaxHp, bool IsNpc = true) : GameEvent(TimeMs);

/// <summary>An entity died, or (<paramref name="AlreadyDead"/>) came into view already dead.</summary>
public sealed record DeathEvent(long TimeMs, uint ActorId, bool AlreadyDead = false) : GameEvent(TimeMs);

/// <summary>One field boss in the map's boss list: alive since <paramref name="AtMs"/>, or back at <paramref name="AtMs"/>.</summary>
/// <param name="SlotId">Map id × 100 + the boss's place in the list (the map's bosses sorted by NPC code).</param>
public sealed record FieldBossSlot(int SlotId, bool Alive, long AtMs, float X = 0, float Y = 0, float Z = 0);

/// <summary>
/// The field boss list of a map (<c>01 91</c>), sent while the in-game map shows it — the respawn timers straight from
/// the server. <paramref name="Count"/> is what the header announces; <paramref name="Slots"/> may stop short of it when
/// a slot could not be read (<see cref="Complete"/> is then false and <paramref name="Raw"/> helps work out why).
/// <paramref name="ServerId"/> is the local character's server (set by the tracker): every server runs its own timers.
/// </summary>
public sealed record FieldBossListEvent(long TimeMs, int MapId, int Count, IReadOnlyList<FieldBossSlot> Slots, byte[] Raw, int ServerId = 0)
    : GameEvent(TimeMs)
{
    public bool Complete => Slots.Count == Count;
}

/// <summary>
/// A skill use announcement (<c>02 38</c>). <paramref name="SkillCode"/> is the raw variant (e.g. 15280140): an effect
/// entity's own ticks carry its caster's variant with a different last digit, which is how it is tied to its owner.
/// </summary>
public sealed record CastEvent(long TimeMs, uint ActorId, uint TargetId, int SkillCode) : GameEvent(TimeMs);

/// <summary>
/// A hit landed (<c>03 38</c>): who hit what with which skill — no damage. On a world boss with a crowd it is all the
/// server sends about most players' hits, so it tells who is fighting even when their damage never arrives.
/// </summary>
public sealed record HitNoticeEvent(long TimeMs, uint ActorId, uint TargetId, int SkillCode) : GameEvent(TimeMs);

/// <summary>
/// A countdown of the instance the player is in (<c>00 61</c>), as the game shows it: <paramref name="Kind"/> 1 is the
/// 30 s wait after entering, 2 the dungeon's own time limit (60 min in Ferocious Horn Den); start and end are the
/// server's epoch ms. Sent on entry and again after every reload of the map (death, teleport) with the same times.
/// </summary>
public sealed record InstanceTimerEvent(long TimeMs, int MapId, int Kind, long StartMs, long EndMs) : GameEvent(TimeMs)
{
    /// <summary>Not the instance's own: a boss's time limit, from <see cref="BossTimeLimitEvent"/>.</summary>
    public const int BossLimit = 0x100;
}

/// <summary>
/// A world object came into view (<c>34 36</c>): gathering nodes, chests, hidden cubes … — template
/// <paramref name="Code"/> at a position. The server sends it once the player is close enough; a hidden cube's chime in
/// the game is the client reacting to this.
/// </summary>
public sealed record WorldObjectSeenEvent(long TimeMs, uint ActorId, int Code, float X, float Y, float Z) : GameEvent(TimeMs);

/// <summary>A world object left view (<c>35 36</c>): picked up, gathered, or out of range.</summary>
public sealed record WorldObjectGoneEvent(long TimeMs, uint ActorId) : GameEvent(TimeMs);

/// <summary>
/// A boss with a time limit entered combat (<c>21 8D</c> with a deadline): the fight is lost at <paramref name="EndMs"/>
/// (server epoch ms; Ferocious Horn Nuakum: 5 minutes).
/// </summary>
public sealed record BossTimeLimitEvent(long TimeMs, uint ActorId, long EndMs) : GameEvent(TimeMs);

/// <summary>Server-side combat state toggle for an NPC (boss engaged / disengaged). KR only so far.</summary>
public sealed record BattleStateEvent(long TimeMs, uint ActorId, bool InCombat) : GameEvent(TimeMs);

/// <summary>A map load. <paramref name="IsTeleport"/> is true for a re-load inside the same map.</summary>
public sealed record ZoneChangedEvent(long TimeMs, int MapId, string ZoneName, bool IsDungeon, bool IsTeleport = false) : GameEvent(TimeMs);

/// <summary>
/// A status effect was put on an entity (<c>2A 38</c>): buffs, debuffs and crowd control alike, on players and NPCs.
/// </summary>
/// <param name="Instance">The effect's slot on the target: <see cref="EffectRemovedEvent"/> names it to end the effect.</param>
/// <param name="EffectCode">The effect itself. A skill's own effects are its code × 10 + n (Poach 12130000 → 121300001);
/// crowd control shared by many skills is 1000002xx / 1000003xx.</param>
/// <param name="DurationMs">Planned duration; 0 for an effect without one.</param>
/// <param name="SkillCode">The skill that applied it; 0 when the record does not carry one.</param>
public sealed record EffectAppliedEvent(long TimeMs, uint TargetId, uint SourceId, uint Instance, int EffectCode,
    int DurationMs, int SkillCode, int Level) : GameEvent(TimeMs);

/// <summary>A status effect ended (<c>2C 38</c>).</summary>
/// <param name="Reason">1 ran out, 11 removed before its time (a break or a cleanse), 7 and 13 replaced or cancelled.</param>
/// <param name="ById">Who took it off, when a skill did (0 otherwise); <paramref name="BySkill"/> is that skill.</param>
public sealed record EffectRemovedEvent(long TimeMs, uint TargetId, uint Instance, byte Reason, uint ById = 0, int BySkill = 0) : GameEvent(TimeMs)
{
    public const byte Expired = 1;
    public const byte Broken = 11;
}

/// <summary>The local player started a craft (<c>6F 8D</c>); the result follows seconds later.</summary>
public sealed record CraftStartedEvent(long TimeMs, int RecipeId) : GameEvent(TimeMs);

/// <summary>Profession XP from a craft (<c>7C 8D</c>), just before its result.</summary>
/// <param name="InLevel">XP inside the current level after the gain.</param>
public sealed record CraftXpEvent(long TimeMs, byte Profession, long InLevel, int Gained) : GameEvent(TimeMs);

/// <summary>The local player's craft ended (<c>71 8D</c>): 0 the normal product, 1 the proc.</summary>
public sealed record CraftResultEvent(long TimeMs, byte Result) : GameEvent(TimeMs);

/// <summary>
/// The local player's gathering attempt ended (<c>33 8D</c>): result 0 gathered, 1 gathered one grade up, 2 failed
/// (then <paramref name="Quantity"/> is 0 and the item is what the node holds). <paramref name="Bonus"/> is a doubling proc.
/// </summary>
public sealed record GatheredEvent(long TimeMs, byte Result, uint NodeId, int ItemCode, int Quantity, int Bonus) : GameEvent(TimeMs);
