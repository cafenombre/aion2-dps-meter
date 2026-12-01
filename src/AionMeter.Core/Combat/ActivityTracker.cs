using AionMeter.Core.Events;

namespace AionMeter.Core.Combat;

/// <summary>One craft of the local player.</summary>
/// <param name="Result">The server's result byte: 0 the normal product, 1 the proc; anything else is taken for a failure
/// (none was in the captures this was read from — the raw value is kept so a real one can be told apart later).</param>
/// <param name="Xp">Profession XP gained; 0 when the server sent none for this craft.</param>
/// <param name="XpInLevel">XP inside the current profession level after this craft; −1 when unknown.</param>
public sealed record CraftRecord(long TimeMs, int RecipeId, byte Result, int Xp, long XpInLevel)
{
    public const byte Normal = 0, Proc = 1;
    public bool IsProc => Result == Proc;
    public bool IsFail => Result is not (Normal or Proc);
}

public sealed record CraftSession(DateTimeOffset StartedAt, long DurationMs, IReadOnlyList<CraftRecord> Crafts)
{
    public int Procs => Crafts.Count(c => c.IsProc);
    public int Fails => Crafts.Count(c => c.IsFail);
    public long Xp => Crafts.Sum(c => (long)c.Xp);
}

/// <summary>One gathering attempt of the local player.</summary>
/// <param name="ItemCode">What came out; for a failure, what the node would have given.</param>
/// <param name="Quantity">Units from the attempt itself (0 on a failure).</param>
/// <param name="Bonus">Extra units from a doubling proc.</param>
/// <param name="Result">0 gathered, 1 gathered one grade up (rarity proc), 2 failed.</param>
public sealed record GatherRecord(long TimeMs, int ItemCode, int Quantity, int Bonus, byte Result)
{
    public const byte Gathered = 0, Upgraded = 1, Failed = 2;
    public bool IsFail => Result >= Failed;
    public int Units => IsFail ? 0 : Quantity + Bonus;
}

public sealed record GatherSession(DateTimeOffset StartedAt, long DurationMs, IReadOnlyList<GatherRecord> Gathers)
{
    public int Units => Gathers.Sum(g => g.Units);
    public int Fails => Gathers.Count(g => g.IsFail);
    public int Doubles => Gathers.Count(g => !g.IsFail && g.Bonus > 0);
    public int Upgrades => Gathers.Count(g => g.Result == GatherRecord.Upgraded);
}

/// <summary>
/// Cuts the local player's crafting and gathering into sessions: one starts with the first craft (or gather) and ends
/// after <see cref="IdleMs"/> without another, or when the meter is reset or closed. Thread-safe.
/// </summary>
public sealed class ActivityTracker
{
    public const long IdleMs = 5 * 60_000;

    private readonly object _gate = new();
    private readonly List<CraftRecord> _crafts = new();
    private readonly List<GatherRecord> _gathers = new();
    private int _recipe;
    private CraftXpEvent? _xp;

    /// <summary>Raised on the calling thread, outside the lock, when a session ends.</summary>
    public event Action<CraftSession>? CraftFinished;
    public event Action<GatherSession>? GatherFinished;

    public void Process(GameEvent e)
    {
        CraftSession? craft = null;
        GatherSession? gather = null;
        lock (_gate)
        {
            (craft, gather) = CloseIdle(e.TimeMs);
            switch (e)
            {
                case CraftStartedEvent s:
                    _recipe = s.RecipeId;
                    _xp = null;
                    break;
                case CraftXpEvent x:
                    _xp = x;
                    break;
                case CraftResultEvent r when _recipe != 0:
                    // The XP record comes a few milliseconds before the result; a failure may come without one.
                    var xp = _xp is { } got && r.TimeMs - got.TimeMs < 3_000 ? got : null;
                    _crafts.Add(new CraftRecord(r.TimeMs, _recipe, r.Result, xp?.Gained ?? 0, xp?.InLevel ?? -1));
                    _xp = null;
                    break;
                case GatheredEvent g:
                    _gathers.Add(new GatherRecord(g.TimeMs, g.ItemCode, g.Quantity, g.Bonus, g.Result));
                    break;
            }
        }
        if (craft is not null) CraftFinished?.Invoke(craft);
        if (gather is not null) GatherFinished?.Invoke(gather);
    }

    public void Tick(long nowMs)
    {
        CraftSession? craft;
        GatherSession? gather;
        lock (_gate) (craft, gather) = CloseIdle(nowMs);
        if (craft is not null) CraftFinished?.Invoke(craft);
        if (gather is not null) GatherFinished?.Invoke(gather);
    }

    /// <summary>Ends both running sessions now.</summary>
    public void Close()
    {
        CraftSession? craft;
        GatherSession? gather;
        lock (_gate) (craft, gather) = CloseIdle(long.MaxValue);
        if (craft is not null) CraftFinished?.Invoke(craft);
        if (gather is not null) GatherFinished?.Invoke(gather);
    }

    /// <summary>The crafting session in progress, for the overlay; null when none.</summary>
    public CraftSession? CurrentCraft()
    {
        lock (_gate) return _crafts.Count == 0 ? null : CraftOf(_crafts);
    }

    public GatherSession? CurrentGather()
    {
        lock (_gate) return _gathers.Count == 0 ? null : GatherOf(_gathers);
    }

    private (CraftSession?, GatherSession?) CloseIdle(long nowMs)
    {
        CraftSession? craft = null;
        GatherSession? gather = null;
        if (_crafts.Count > 0 && nowMs - _crafts[^1].TimeMs > IdleMs)
        {
            craft = CraftOf(_crafts);
            _crafts.Clear();
        }
        if (_gathers.Count > 0 && nowMs - _gathers[^1].TimeMs > IdleMs)
        {
            gather = GatherOf(_gathers);
            _gathers.Clear();
        }
        return (craft, gather);
    }

    private static CraftSession CraftOf(List<CraftRecord> list) =>
        new(DateTimeOffset.FromUnixTimeMilliseconds(list[0].TimeMs), list[^1].TimeMs - list[0].TimeMs, list.ToList());

    private static GatherSession GatherOf(List<GatherRecord> list) =>
        new(DateTimeOffset.FromUnixTimeMilliseconds(list[0].TimeMs), list[^1].TimeMs - list[0].TimeMs, list.ToList());
}

/// <summary>
/// Profession levels worked out from the XP the server reports: when the XP inside the level drops after a craft, the
/// level it just filled is the one whose size matches. XP per level is the game's own table (client 2026-10-28).
/// </summary>
public static class CraftLevels
{
    // XP to go from level N to N + 1, index N − 1; level 50 asks for the promotion quest instead of XP.
    private static readonly int[] LevelXp =
    [
        26, 28, 32, 34, 32, 33, 35, 36, 38, 40, 42, 44, 46, 48, 54, 59, 62, 66, 69, 72,
        113, 119, 125, 131, 138, 145, 151, 159, 167, 175, 186, 198, 210, 224, 238, 253, 269, 286, 304, 323,
        344, 365, 388, 413, 439, 467, 496, 527, 560, 0,
        602, 621, 639, 660, 680, 701, 722, 745, 768, 792, 820, 850, 881, 913, 945, 980, 1015, 1052, 1089, 1137,
        1186, 1236, 1291, 1346, 1404, 1465, 1528, 1593, 1663, 1735, 1809, 1888, 1970, 2053, 2143, 2235, 2330, 2432, 2537, 2645,
        2761, 2879, 3002, 3133, 3268, 3406, 3556, 3709, 3865,
    ];

    /// <summary>
    /// The level each craft was made at, for crafts of one profession in order; 0 where it cannot be known. A level-up
    /// inside the list fixes every craft before and after it; without one, <paramref name="knownLevel"/> (the level the
    /// profession was last seen at) is used if the XP readings still fit inside it.
    /// </summary>
    public static int[] LevelsOf(IReadOnlyList<CraftRecord> crafts, int knownLevel = 0)
    {
        var levels = new int[crafts.Count];
        var anchor = -1;
        for (var i = 1; i < crafts.Count; i++)
        {
            var before = crafts[i - 1].XpInLevel;
            var c = crafts[i];
            if (before < 0 || c.XpInLevel < 0 || c.Xp <= 0 || c.XpInLevel >= before + c.Xp) continue;
            var size = before + c.Xp - c.XpInLevel;
            var filled = Array.IndexOf(LevelXp, (int)size) + 1; // the level that was just completed
            if (filled <= 0 || Array.LastIndexOf(LevelXp, (int)size) + 1 != filled) continue; // two levels share a size: ambiguous
            levels[i - 1] = filled;
            levels[i] = filled + 1;
            if (anchor < 0) anchor = i;
        }
        if (anchor < 0)
        {
            if (knownLevel is < 1 or > 99 || crafts.Any(c => c.XpInLevel >= LevelXp[knownLevel - 1] && LevelXp[knownLevel - 1] > 0)) return levels;
            Array.Fill(levels, knownLevel);
            return levels;
        }
        // Spread from each level-up: backwards the level stays until the previous level-up, forwards likewise.
        for (var i = anchor - 2; i >= 0; i--) if (levels[i] == 0) levels[i] = levels[i + 1];
        for (var i = 1; i < levels.Length; i++) if (levels[i] == 0) levels[i] = levels[i - 1];
        return levels;
    }
}
