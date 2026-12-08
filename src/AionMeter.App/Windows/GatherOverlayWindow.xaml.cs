using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using AionMeter.App.Services;
using AionMeter.Core;
using AionMeter.Core.Combat;

namespace AionMeter.App.Windows;

/// <summary>
/// The gathering session so far — units, ×2 procs, rarity procs, fails and what the haul is worth at market prices —
/// from the first gather until the session ends (Settings → Gathering overlay). Never takes the focus; it can be
/// dragged, and the Recap button opens the sessions window.
/// </summary>
public partial class GatherOverlayWindow : Window
{
    private static readonly Brush Gold = Frozen(0xEC, 0xCB, 0x82), Red = Frozen(0xEF, 0x4D, 0x56), Dim = Frozen(0x6B, 0x75, 0x90);
    private readonly AppSettings? _settings;
    private bool _dragging;

    public GatherOverlayWindow(AppSettings? settings = null)
    {
        _settings = settings;
        InitializeComponent();
        MouseLeftButtonDown += (_, e) =>
        {
            if (e.ButtonState != System.Windows.Input.MouseButtonState.Pressed) return;
            // Crossing to a screen with another scaling resizes the card, and a resize puts it back where the settings
            // say: not while it is in the hand.
            _dragging = true;
            try { DragMove(); }
            finally { _dragging = false; }
            if (_settings is null) return;
            _settings.GatherOverlayLeft = Left;
            _settings.GatherOverlayTop = Top;
            _settings.Save();
        };
        SourceInitialized += (_, _) =>
        {
            var hwnd = new WindowInteropHelper(this).Handle;
            NativeMethods.SetExStyle(hwnd, NativeMethods.WS_EX_NOACTIVATE | NativeMethods.WS_EX_TOOLWINDOW);
        };
        SizeChanged += (_, _) => Place();
    }

    /// <summary>Shows the card for the session in progress, or hides it.</summary>
    public void Update(GatherSession? session, MarketValues values, long nowMs)
    {
        if (session is null)
        {
            if (IsVisible) Hide();
            return;
        }
        values.Want([], session.Gathers.Select(g => g.ItemCode));
        Fill(session, values, nowMs - session.StartedAt.ToUnixTimeMilliseconds());
        if (!IsVisible) Show();
    }

    /// <summary>The card's numbers (the render tool calls this alone).</summary>
    public void Fill(GatherSession session, MarketValues values, long elapsedMs)
    {
        var text = UiText.Current;
        ClockText.Text = Format.ClockShort(Math.Max(0, elapsedMs));
        UnitsText.Text = session.Units.ToString();
        DoubleText.Text = session.Doubles.ToString();
        UpgradeText.Text = session.Upgrades.ToString();
        FailText.Text = session.Fails.ToString();
        FailText.Foreground = session.Fails > 0 ? Red : Dim;
        double value = 0;
        var unpriced = 0;
        foreach (var g in session.Gathers.Where(g => !g.IsFail))
        {
            if (values.Item(g.ItemCode)?.Price is { } price) value += price * g.Units;
            else unpriced++;
        }
        ValueText.Text = value > 0 ? Format.Compact(value) : "—";
        ValueText.Foreground = value > 0 ? Gold : Dim;
        var hours = elapsedMs / 3_600_000.0;
        DetailText.Text = string.Format(text.GatherAttempts, session.Gathers.Count)
                          + (value > 0 && elapsedMs >= 60_000 ? " · " + string.Format(text.GatherPerHour, Format.Compact(value / hours)) : "")
                          + (unpriced > 0 ? " · " + string.Format(text.CraftUnpriced, unpriced) : "");
    }

    private void Recap_Click(object sender, RoutedEventArgs e) => AppHost.Current.ShowActivity();

    /// <summary>UI placement: the card shows sample numbers so that it can be dragged outside a session.</summary>
    public void SetPlacing(bool on, MarketValues values)
    {
        if (on)
        {
            Fill(new GatherSession(DateTimeOffset.Now, 0,
            [
                new GatherRecord(0, 0, 3, 0, GatherRecord.Gathered), new GatherRecord(0, 0, 3, 3, GatherRecord.Gathered),
                new GatherRecord(0, 0, 3, 0, GatherRecord.Upgraded), new GatherRecord(0, 0, 0, 0, GatherRecord.Failed),
            ]), values, 95_000);
            Show();
        }
        else Hide();
    }

    /// <summary>Where it was dragged to, else the right edge of the primary screen, a little over half-way down.</summary>
    public void Place()
    {
        if (_dragging) return;
        if (_settings is { GatherOverlayLeft: { } left, GatherOverlayTop: { } top })
        {
            Left = Math.Clamp(left, SystemParameters.VirtualScreenLeft, SystemParameters.VirtualScreenLeft + SystemParameters.VirtualScreenWidth - ActualWidth);
            Top = Math.Clamp(top, SystemParameters.VirtualScreenTop, SystemParameters.VirtualScreenTop + SystemParameters.VirtualScreenHeight - ActualHeight);
            return;
        }
        var area = SystemParameters.WorkArea;
        Left = area.Right - ActualWidth - 6;
        Top = area.Top + area.Height * 0.55;
    }

    private static Brush Frozen(byte r, byte g, byte b)
    {
        var brush = new SolidColorBrush(Color.FromRgb(r, g, b));
        brush.Freeze();
        return brush;
    }
}
