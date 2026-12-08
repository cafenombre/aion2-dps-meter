using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using AionMeter.Core.Combat;

namespace AionMeter.App.Services;

public enum HistoryMode
{
    BossesOnly,
    BossesAndLong,
    All,
}

public sealed class AppSettings
{
    public static string AppDataDir { get; } =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "AionMeter");

    private static string FilePath => Path.Combine(AppDataDir, "settings.json");

    private static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() },
    };

    // Overlay window
    public double OverlayLeft { get; set; } = 80;
    public double OverlayTop { get; set; } = 160;
    public double OverlayWidth { get; set; } = 460;
    public double OverlayHeight { get; set; } = 330;
    public double BackgroundOpacity { get; set; } = 0.9;
    public bool Locked { get; set; }
    public bool ClickThrough { get; set; }
    public bool OverlayVisible { get; set; } = true;
    /// <summary>Bring the overlay up by itself when a boss is fought nearby or you hit anything.</summary>
    public bool AutoShow { get; set; } = true;
    /// <summary>An overlay that came up by itself hides again after this long out of combat; 0 = stays up.</summary>
    public int AutoHideSeconds { get; set; } = 60;
    /// <summary>Bring the overlay up when the meter starts and when it finds the game, so a player sees it is running.</summary>
    public bool ShowOnStart { get; set; } = true;

    // Boss respawn timers
    /// <summary>Tray notification this many minutes before a tracked boss respawns; 0 = off.</summary>
    public int BossAlertMinutes { get; set; } = 2;

    // Meter
    public TargetMode TargetMode { get; set; } = TargetMode.BossOnly;
    /// <summary>True: the leader's bar is full and the rest are sized against it. False: bars show share of party damage.</summary>
    public bool BarsRelativeToTop { get; set; } = true;
    public int MaxRows { get; set; } = 10;
    public const int MinRowSize = 50, MaxRowSize = 100;
    /// <summary>Overlay row size in percent of the original (Settings → Overlay, or Ctrl + wheel over the rows).</summary>
    public int RowSize { get; set; } = 100;
    /// <summary>Gear score and combat power after the names in the overlay (when the party roster gave them).</summary>
    public bool ShowGear { get; set; } = true;
    /// <summary>Two lines per player: the name alone on the first, gear score / combat power and the damage figures on
    /// the second — readable on a narrow overlay, where one line cuts the names short.</summary>
    public bool TwoLineRows { get; set; } = true;
    public bool ShowBossPanel { get; set; } = true;
    /// <summary>The overlay lists only your own row (the toolbar's solo button).</summary>
    public bool SoloMode { get; set; }
    /// <summary>The hidden cube card (and listening to the game's sound for it) while the server has a hidden cube in
    /// view. Off unless ticked — unlocking does not tick it: unlike the meter it points at something the game hides.
    /// Stored as "CubeSearch" since 0.2.12, so every copy starts with it off again.</summary>
    [System.Text.Json.Serialization.JsonPropertyName("CubeSearch")]
    public bool CubeAlert { get; set; }
    /// <summary>The cube hint was unlocked with its code (Settings в†’ Code); until then it is hidden and off.</summary>
    public bool CubeUnlocked { get; set; }

    /// <summary>
    /// Safe mode: the meter is an ordinary window (frame, taskbar button, not kept above other windows, never
    /// see-through or click-through) instead of a layer over the game, and the hidden cube hint is off whatever its box
    /// says. Takes effect when the app starts (Settings restarts it).
    /// </summary>
    public bool SafeMode { get; set; }

    /// <summary>The cube hint is on: unlocked, ticked, and not in safe mode.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public bool CubeHintOn => CubeUnlocked && CubeAlert && !SafeMode;

    // SHA-256 of the cube hint's codes (the codes themselves are not in the source): the owner's, and one to hand out.
    private static readonly string[] CubeCodeHashes =
    [
        "567820b74c4a1d2d59b36153dd6d22fc3900e4b2419add0cbbb458c398cbd2ba",
        "21061c6c79565855e6b8df1d29c7993a2c469e2fe50626b80249013b7675d782",
    ];

    /// <summary>True for one of the cube hint's codes (spaces and letter case do not matter).</summary>
    public static bool IsCubeCode(string? code)
    {
        if (string.IsNullOrWhiteSpace(code)) return false;
        var bytes = System.Text.Encoding.UTF8.GetBytes(code.Trim().ToUpperInvariant());
        return CubeCodeHashes.Contains(Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(bytes)));
    }
    public int IdleTimeoutSec { get; set; } = 10;
    public int BossIdleTimeoutSec { get; set; } = 30;

    /// <summary>Interface and skill / NPC name language: "en" (default) or "ru".</summary>
    public string Language { get; set; } = "en";

    /// <summary>Fetch skill icons from the official AION 2 game-data CDN (cached locally).</summary>
    public bool DownloadIcons { get; set; } = true;

    // Updates
    /// <summary>Ask GitHub for a newer version shortly after start and every few hours.</summary>
    public bool CheckUpdates { get; set; } = true;
    /// <summary>Installed copies download a new version by themselves and install it at a quiet moment.</summary>
    public bool AutoInstallUpdates { get; set; } = true;
    /// <summary>A version the user chose to skip ("0.2.0"): not announced again, a newer one is.</summary>
    public string? SkippedUpdate { get; set; }

    /// <summary>
    /// Address of a companion site that answers <c>/craft/valeurs</c> (market prices of recipes and items) and takes
    /// <c>/craft/xp</c> readings. Empty: crafting and gathering are counted, without money.
    /// </summary>
    public string CompanionSiteUrl { get; set; } = "";

    /// <summary>The card shown during a crafting session.</summary>
    public bool CraftOverlay { get; set; } = true;
    /// <summary>Where the crafting card was dragged to; null until then (right edge of the screen).</summary>
    public double? CraftOverlayLeft { get; set; }
    public double? CraftOverlayTop { get; set; }

    /// <summary>The card shown during a gathering session, and where it was dragged to.</summary>
    public bool GatherOverlay { get; set; } = true;
    public double? GatherOverlayLeft { get; set; }
    public double? GatherOverlayTop { get; set; }

    /// <summary>The card shown while another player's hard control runs on the local character.</summary>
    public bool ControlAlert { get; set; } = true;
    /// <summary>Where the card was dragged to in UI placement mode (its centre and its top); null until then.</summary>
    public double? ControlAlertX { get; set; }
    public double? ControlAlertTop { get; set; }

    /// <summary>The lines shown when a theostone goes off and while a control of ours runs on another player. Off
    /// unless ticked.</summary>
    public bool ProcFeed { get; set; }
    public double? ProcFeedX { get; set; }
    public double? ProcFeedTop { get; set; }

    /// <summary>Where the hidden cube card was dragged to.</summary>
    public double? CubeAlertX { get; set; }
    public double? CubeAlertTop { get; set; }

    /// <summary>Every card back to its default place (UI placement → Reset positions). The meter itself keeps its own.</summary>
    public void ResetCardPlaces()
    {
        ControlAlertX = ControlAlertTop = ProcFeedX = ProcFeedTop = CubeAlertX = CubeAlertTop = null;
        CraftOverlayLeft = CraftOverlayTop = GatherOverlayLeft = GatherOverlayTop = null;
    }

    // Capture / storage
    public bool SaveHistory { get; set; } = true;
    public HistoryMode HistoryMode { get; set; } = HistoryMode.BossesAndLong;
    /// <summary>For <see cref="HistoryMode.BossesAndLong"/>: non-boss fights shorter than this are not saved.</summary>
    public int HistoryMinSeconds { get; set; } = 20;
    public bool RecordPackets { get; set; }
    public string? CaptureDevice { get; set; }

    // Hotkeys (modifier+key, parsed by HotkeyManager)
    public string HotkeyToggleOverlay { get; set; } = "Ctrl+Shift+D";
    public string HotkeyReset { get; set; } = "Ctrl+Shift+R";
    public string HotkeyClickThrough { get; set; } = "Ctrl+Shift+L";
    public string HotkeyTimers { get; set; } = "Ctrl+Shift+T";

    /// <summary>Bumped when the overlay layout changes enough that saved sizes no longer fit.</summary>
    public int LayoutVersion { get; set; } // 0 when missing from an older settings file; new installs get it in Load()
    private const int CurrentLayout = 4;

    public static AppSettings Load()
    {
        try
        {
            if (File.Exists(FilePath))
            {
                var s = JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(FilePath), Json) ?? new AppSettings();
                if (s.LayoutVersion < 3)
                {
                    // v3 = card layout (portrait header, two-line rows): the old compact size is too small for it.
                    s.OverlayWidth = Math.Max(s.OverlayWidth, 470);
                    s.OverlayHeight = Math.Max(s.OverlayHeight, 540);
                }
                if (s.LayoutVersion < 4)
                {
                    // v4 = English / Russian switch. Earlier builds picked the language from Windows on their own;
                    // the default is now English until the user chooses.
                    s.Language = "en";
                }
                s.Language = UiText.Normalize(s.Language);
                s.LayoutVersion = CurrentLayout;
                return s;
            }
        }
        catch (Exception ex) when (ex is IOException or JsonException)
        {
        }
        return new AppSettings { LayoutVersion = CurrentLayout };
    }

    /// <summary>Throw-away settings (render tool): never written to disk.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public bool Transient { get; init; }

    public void Save()
    {
        if (Transient) return;
        Directory.CreateDirectory(AppDataDir);
        // Written aside, then swapped in: Windows shutting the app down mid-write must not leave an empty settings.json.
        var tmp = FilePath + ".tmp";
        File.WriteAllText(tmp, JsonSerializer.Serialize(this, Json));
        File.Move(tmp, FilePath, overwrite: true);
    }

    public void ApplyTo(MeterOptions options)
    {
        options.TargetMode = TargetMode;
        options.IdleTimeoutMs = Math.Clamp(IdleTimeoutSec, 3, 120) * 1000;
        options.BossIdleTimeoutMs = Math.Clamp(BossIdleTimeoutSec, 5, 300) * 1000;
    }
}
