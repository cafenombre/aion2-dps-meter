namespace AionMeter.Core.Protocol;

/// <summary>
/// Opcodes as the two bytes appear on the wire (first byte, second byte), written as <c>0xAABB</c> where AA is the
/// first byte. Values are for the post-June-2026 client (Global launched after that patch).
/// </summary>
public static class Opcodes
{
    public static ushort Of(byte first, byte second) => (ushort)(first << 8 | second);

    public const ushort Heartbeat = 0x0036;      // 8 data bytes, ~19/s
    public const ushort SelfInfo = 0x3336;       // own character
    public const ushort PlayerInfo = 0x4536;     // another player
    public const ushort PlayerInfoOld = 0x4436;  // pre-June-2026 player record
    public const ushort Spawn = 0x4136;          // NPC / summon / effect entity
    public const ushort Death = 0x4236;
    public const ushort MapLoad = 0x2136;
    public const ushort Teleport = 0x2336;
    public const ushort Cast = 0x0238;           // skill use announcement (players and effect entities)
    public const ushort HitNotice = 0x0338;      // a hit landed: actor, target, skill — no damage
    public const ushort Damage = 0x0438;
    public const ushort Dot = 0x0538;
    public const ushort RemainHp = 0x008D;
    public const ushort InstanceTimer = 0x0061;  // map u32, kind u8, start u64 ms, end u64 ms
    public const ushort ObjectSpawn = 0x3436;    // a world object in view: id, 2 bytes, template u32, x y z f32 …
    public const ushort ObjectGone = 0x3536;     // id, reason bytes
    public const ushort KillCredit = 0x048D;
    public const ushort BattleToggle = 0x218D;   // KR only, unverified on Global
    public const ushort HpMp = 0x1B92;
    public const ushort PartyRoster = 0x0297;
    public const ushort EffectApplied = 0x2A38;  // target, n × (kind u8, slot varint, effect u32, duration u64, end u64, caster, level u8, [skill u32], 0, x y z)
    public const ushort EffectRemoved = 0x2C38;  // target, n × (0, slot varint, reason u8)
    public const ushort CraftStart = 0x6F8D;     // 00 05 00, recipe u32, chosen materials
    public const ushort CraftXp = 0x7C8D;        // profession u8, XP in level u64, XP gained u64
    public const ushort CraftResult = 0x718D;    // result u8 (0 normal, 1 proc), 05 00 00
    public const ushort GatherResult = 0x338D;   // result u8, 3A, node varint, item u32, quantity u32, bonus u32
    public const ushort FieldBossList = 0x0191;  // a map's field bosses: alive since / back at (in-game map list)

    public static string Name(ushort op) => op switch
    {
        Heartbeat => "Heartbeat",
        SelfInfo => "SelfInfo",
        PlayerInfo or PlayerInfoOld => "PlayerInfo",
        Spawn => "Spawn",
        Death => "Death",
        MapLoad => "MapLoad",
        Teleport => "Teleport",
        Cast => "Cast",
        Damage => "Damage",
        Dot => "Dot",
        RemainHp => "RemainHp",
        KillCredit => "KillCredit",
        BattleToggle => "BattleToggle",
        HpMp => "HpMp",
        PartyRoster => "PartyRoster",
        EffectApplied => "EffectOn",
        EffectRemoved => "EffectOff",
        CraftStart => "CraftStart",
        CraftXp => "CraftXp",
        CraftResult => "CraftResult",
        GatherResult => "Gathered",
        FieldBossList => "FieldBosses",
        _ => $"{op >> 8:x2} {op & 0xFF:x2}",
    };
}
