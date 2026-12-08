using AionMeter.Core.Events;
using AionMeter.Core.Game;

namespace AionMeter.Core.Combat;

/// <summary>What a status effect does to its target, as far as the recap cares.</summary>
public enum ControlKind
{
    Debuff = 0,
    Stun,
    Knockdown,
    Root,
    Silence,
    Blind,
    Slow,
    Pull,
    Knockback,
    /// <summary>A theostone going off: not an effect with a duration, a proc worth seeing.</summary>
    Theostone,
}

/// <summary>
/// Which effect codes are crowd control. Read from EU captures of 2026-11-29 (a duel and an arena match), each label
/// confirmed by the player who was in them. Control shared by many skills has a generic code (1000002xx …); some skills
/// carry their own (Sealing Arrow's silence). The last digit of a generic code is taken to be a variant — only x1 was seen.
/// </summary>
public static class ControlCatalog
{
    public static ControlKind KindOf(int effectCode) => effectCode switch
    {
        141600201 => ControlKind.Silence,   // Sealing Arrow
        121300001 => ControlKind.Pull,      // Poach
        _ => (effectCode / 10) switch
        {
            10000030 => ControlKind.Stun,       // Shadowstrike, Spiral Slice
            10000031 => ControlKind.Knockdown,  // Shield Smite
            10000032 => ControlKind.Knockdown,  // Doom Shield
            10000020 => ControlKind.Root,       // Shackling Arrow, Poach
            10000004 => ControlKind.Slow,       // Snare Shot
            10000070 => ControlKind.Blind,      // Illusory Arrow
            10000042 => ControlKind.Knockback,  // Melee Fire
            _ => ControlKind.Debuff,
        },
    };

    /// <summary>
    /// A crowd control, as opposed to the buffs, heals and class debuffs players put on each other all the time: a
    /// kind listed above, or a code of the game's shared status range (1000xxxxx, where stun, root, slow … live) that
    /// is not named yet — kept, as <see cref="ControlKind.Debuff"/>, so that it can be named.
    /// </summary>
    public static bool IsControl(int effectCode) => KindOf(effectCode) != ControlKind.Debuff || effectCode / 100_000 == 1000;

    /// <summary>
    /// The skills of theostones (30 0xx xxx, "Theostone: Bargott's Ember" …): a hit, a heal or an effect carrying one
    /// is the stone going off.
    /// </summary>
    public static bool IsTheostone(int skillCode) => skillCode is >= 30_000_000 and < 31_000_000;

    /// <summary>Effects that take the character out of the player's hands, as opposed to a debuff or a slow.</summary>
    public static bool IsHard(ControlKind kind) =>
        kind is ControlKind.Stun or ControlKind.Knockdown or ControlKind.Root or ControlKind.Silence or ControlKind.Blind;
}

/// <summary>One effect between the local player and another player.</summary>
/// <param name="Received">True when it was put on us, false when we put it on <paramref name="Other"/>.</param>
/// <param name="PlannedMs">The duration the server announced.</param>
/// <param name="ActualMs">How long it really stayed; −1 when its end was never seen (the fight or the zone ended first).</param>
/// <param name="Broken">It was removed before its time by a break or a cleanse.</param>
/// <param name="BrokenBySkill">The skill that removed it, when the server named one.</param>
public sealed record ControlEntry(
    long StartMs,
    bool Received,
    ControlKind Kind,
    string Other,
    GameClass OtherClass,
    int SkillCode,
    int EffectCode,
    int PlannedMs,
    int ActualMs,
    bool Broken,
    int BrokenBySkill = 0)
{
    /// <summary>The time to count for this effect: what was seen, or what was announced when its end was not.</summary>
    public int CountedMs => ActualMs >= 0 ? ActualMs : PlannedMs;
}

/// <summary>A hard control running on the local player: what, from whom, until when (epoch ms).</summary>
public sealed record ActiveControl(ControlKind Kind, int SkillCode, string Other, long StartMs, long EndMs);

/// <summary>
/// One line of the live feed: a theostone that just went off (either way, on a player or a monster), or a control the
/// local player put on another player and that still runs.
/// </summary>
/// <param name="Received">True when it happened to the local player.</param>
/// <param name="Other">The other side's name; empty when it has none.</param>
/// <param name="EndMs">When the line goes away: the end of the control, or a few seconds after a proc.</param>
public sealed record ProcNotice(long StartMs, bool Received, ControlKind Kind, int SkillCode, string Other, long EndMs);

/// <summary>Totals of one kind of control, one direction.</summary>
public sealed record ControlTotal(ControlKind Kind, int Count, long TotalMs, int Broken);

/// <summary>A stretch of player-versus-player fighting, seen through the effects exchanged.</summary>
public sealed record PvpSession(
    DateTimeOffset StartedAt,
    long DurationMs,
    string SelfName,
    GameClass SelfClass,
    string? Zone,
    IReadOnlyList<string> Opponents,
    IReadOnlyList<ControlEntry> Entries)
{
    public IReadOnlyList<ControlTotal> Totals(bool received) => Entries
        .Where(e => e.Received == received && e.Kind != ControlKind.Debuff)
        .GroupBy(e => e.Kind)
        .Select(g => new ControlTotal(g.Key, g.Count(), g.Sum(e => (long)e.CountedMs), g.Count(e => e.Broken)))
        .OrderByDescending(t => t.TotalMs)
        .ToList();

    /// <summary>Time spent under hard control (stun, knockdown, root, silence, blind), overlaps counted once.</summary>
    public long HardControlMs(bool received)
    {
        long total = 0, until = long.MinValue;
        foreach (var e in Entries.Where(e => e.Received == received && ControlCatalog.IsHard(e.Kind)).OrderBy(e => e.StartMs))
        {
            var end = e.StartMs + e.CountedMs;
            if (end <= until) continue;
            total += end - Math.Max(e.StartMs, until);
            until = end;
        }
        return total;
    }
}

/// <summary>
/// Follows the status effects exchanged between the local player and other players and cuts them into sessions: one
/// starts with the first effect and ends after <see cref="IdleMs"/> without any, or when the zone changes.
/// Not thread-safe: the combat tracker calls it under its own lock.
/// </summary>
public sealed class ControlTracker
{
    public const long IdleMs = 30_000;

    /// <summary>How long a theostone's proc stays in the live feed.</summary>
    public const long ProcShownMs = 4_000;

    /// <summary>Records of one proc arrive together (a hit and its effect): within this they are one.</summary>
    private const long SameProcMs = 700;

    private sealed class Open
    {
        public required long StartMs;
        public required bool Received;
        public required uint OtherId;
        public required int SkillCode;
        public required int EffectCode;
        public required int PlannedMs;
        public int ActualMs = -1;
        public bool Broken;
        public int BrokenBySkill;
        public bool Stone;
    }

    private sealed record Proc(long TimeMs, bool Received, uint OtherId, int SkillCode);

    private readonly List<Open> _entries = new();
    private readonly Dictionary<(uint Target, uint Slot), Open> _open = new();
    private readonly List<PvpSession> _finished = new();
    private readonly List<Proc> _procs = new();
    private long _lastMs;

    /// <summary>For recordings that never announce the local player: its entity id, given by hand.</summary>
    public uint? SelfOverride { get; set; }

    public bool IsActive => _entries.Count > 0;

    public void Process(GameEvent e, EntityRegistry entities)
    {
        CheckIdle(e.TimeMs, entities);
        var self = SelfOverride ?? entities.SelfId;
        switch (e)
        {
            case DamageEvent d when self is { } me:
                Stone(d.TimeMs, d.SourceId, d.TargetId, d.SkillCode, me, entities);
                break;
            case HealEvent h when self is { } me:
                Stone(h.TimeMs, h.SourceId, h.TargetId, h.SkillCode, me, entities);
                break;
            case EffectAppliedEvent a when self is { } me:
            {
                Stone(a.TimeMs, a.SourceId, a.TargetId, a.SkillCode, me, entities);
                var received = a.TargetId == me;
                var other = received ? a.SourceId : a.TargetId;
                if (other == me || (!received && a.SourceId != me)) break;
                // Monsters debuff too: the other side has to be a player — one the server announced, or one using a
                // class skill (codes 11…18 million) when it was in view before the meter started.
                if (received && a.SkillCode is >= 11_000_000 and < 19_000_000) entities.MarkPlayerLike(other);
                if (!entities.IsPlayerLike(other)) break;
                // A party's buffs and heals are effects from players too: only crowd control counts.
                if (!ControlCatalog.IsControl(a.EffectCode)) break;
                var open = new Open
                {
                    StartMs = a.TimeMs, Received = received, OtherId = other, SkillCode = a.SkillCode,
                    EffectCode = a.EffectCode, PlannedMs = a.DurationMs,
                };
                _entries.Add(open);
                _open[(a.TargetId, a.Instance)] = open;
                _lastMs = a.TimeMs;
                break;
            }
            case EffectRemovedEvent r:
                if (!_open.Remove((r.TargetId, r.Instance), out var ended)) break;
                ended.ActualMs = (int)Math.Clamp(r.TimeMs - ended.StartMs, 0, int.MaxValue);
                ended.Broken = r.Reason == EffectRemovedEvent.Broken && ended.ActualMs < ended.PlannedMs - 300;
                if (ended.Broken) ended.BrokenBySkill = r.BySkill;
                _lastMs = Math.Max(_lastMs, r.TimeMs);
                break;
            case ZoneChangedEvent { IsTeleport: false } z when z.MapId != entities.MapId:
                Close(entities); // entity ids do not survive a zone change
                break;
        }
    }

    /// <summary>
    /// A theostone's skill between the local player and anything: kept for the live feed, and written into the PvP
    /// session when the other side is a player.
    /// </summary>
    private void Stone(long timeMs, uint source, uint target, int skill, uint me, EntityRegistry entities)
    {
        if (!ControlCatalog.IsTheostone(skill) || (source != me && target != me)) return;
        var received = source != me;
        var other = received ? source : target;
        var stone = skill / 10; // the last digit is a variant
        if (_procs.Any(p => p.Received == received && p.OtherId == other && p.SkillCode / 10 == stone && timeMs - p.TimeMs < SameProcMs)) return;
        _procs.RemoveAll(p => timeMs - p.TimeMs > 60_000);
        _procs.Add(new Proc(timeMs, received, other, skill));
        if (other == me || !entities.IsPlayerLike(other)) return;
        _entries.Add(new Open
        {
            StartMs = timeMs, Received = received, OtherId = other, SkillCode = skill, EffectCode = 0, PlannedMs = 0,
            ActualMs = 0, Stone = true,
        });
        _lastMs = Math.Max(_lastMs, timeMs);
    }

    /// <summary>
    /// The live feed at <paramref name="nowMs"/>: theostones that went off in the last seconds, and the named controls
    /// the local player has running on other players, oldest first.
    /// </summary>
    public IReadOnlyList<ProcNotice> Notices(long nowMs, EntityRegistry entities)
    {
        var list = new List<ProcNotice>();
        foreach (var p in _procs)
        {
            if (p.TimeMs + ProcShownMs <= nowMs || p.TimeMs > nowMs + 2_000) continue;
            list.Add(new ProcNotice(p.TimeMs, p.Received, ControlKind.Theostone, p.SkillCode, NameOf(p.OtherId, entities), p.TimeMs + ProcShownMs));
        }
        foreach (var o in _open.Values)
        {
            if (o.Received || o.Stone || ControlCatalog.KindOf(o.EffectCode) == ControlKind.Debuff) continue;
            if (o.StartMs + o.PlannedMs <= nowMs || o.StartMs > nowMs + 2_000) continue;
            list.Add(new ProcNotice(o.StartMs, false, ControlCatalog.KindOf(o.EffectCode), o.SkillCode, NameOf(o.OtherId, entities), o.StartMs + o.PlannedMs));
        }
        list.Sort((a, b) => a.StartMs.CompareTo(b.StartMs));
        return list;
    }

    private static string NameOf(uint id, EntityRegistry entities)
    {
        if (id == entities.SelfId) return "";
        if (entities.TryGetPlayer(id, out var p) && p.Name.Length > 0) return p.Name;
        return entities.IsKnownNpc(id) ? entities.NpcName(id) : entities.IsPlayerLike(id) ? $"#{id}" : "";
    }

    public void Tick(long nowMs, EntityRegistry entities) => CheckIdle(nowMs, entities);

    /// <summary>
    /// The hard control on the local player right now, for the live alert: of those still running, the one that ends
    /// last. An effect whose end packet never came stops counting when its announced time is up.
    /// </summary>
    public ActiveControl? Active(long nowMs, EntityRegistry entities)
    {
        Open? best = null;
        foreach (var o in _open.Values)
        {
            if (!o.Received || !ControlCatalog.IsHard(ControlCatalog.KindOf(o.EffectCode))) continue;
            if (o.StartMs + o.PlannedMs <= nowMs || o.StartMs > nowMs + 2_000) continue;
            if (best is null || o.StartMs + o.PlannedMs > best.StartMs + best.PlannedMs) best = o;
        }
        if (best is null) return null;
        var e = ToEntry(best, entities);
        return new ActiveControl(e.Kind, e.SkillCode, e.Other, best.StartMs, best.StartMs + best.PlannedMs);
    }

    /// <summary>Ends the running session now (meter reset, end of a recording).</summary>
    public void Close(EntityRegistry entities)
    {
        _open.Clear();
        if (_entries.Count == 0) return;
        var self = entities.Self;
        var entries = _entries.Select(o => ToEntry(o, entities)).ToList();
        var first = entries[0].StartMs;
        // A lone unnamed status from a passer-by is not a fight worth a file.
        if (entries.Any(x => x.Kind != ControlKind.Debuff) || entries.Count >= 3)
        {
            _finished.Add(new PvpSession(
                DateTimeOffset.FromUnixTimeMilliseconds(first),
                Math.Max(_lastMs, entries.Max(x => x.StartMs + Math.Max(0, x.ActualMs))) - first,
                self?.Name ?? "",
                self?.Class ?? GameClass.Unknown,
                entities.ZoneName,
                entries.Select(x => x.Other).Distinct().ToList(),
                entries));
        }
        _entries.Clear();
    }

    /// <summary>Sessions that ended since the last call.</summary>
    public IReadOnlyList<PvpSession> TakeFinished()
    {
        if (_finished.Count == 0) return Array.Empty<PvpSession>();
        var done = _finished.ToList();
        _finished.Clear();
        return done;
    }

    private void CheckIdle(long nowMs, EntityRegistry entities)
    {
        if (_entries.Count > 0 && nowMs - _lastMs > IdleMs) Close(entities);
    }

    private static ControlEntry ToEntry(Open o, EntityRegistry entities)
    {
        var known = entities.TryGetPlayer(o.OtherId, out var p);
        return new ControlEntry(o.StartMs, o.Received, o.Stone ? ControlKind.Theostone : ControlCatalog.KindOf(o.EffectCode),
            known && p.Name.Length > 0 ? p.Name : $"#{o.OtherId}", known ? p.Class : GameClass.Unknown,
            o.SkillCode, o.EffectCode, o.PlannedMs, o.ActualMs, o.Broken, o.BrokenBySkill);
    }
}
