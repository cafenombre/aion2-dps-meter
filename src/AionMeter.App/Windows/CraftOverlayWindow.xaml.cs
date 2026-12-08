using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using AionMeter.App.Services;
using AionMeter.Core;
using AionMeter.Core.Combat;

namespace AionMeter.App.Windows;

/// <summary>
/// The crafting session so far — crafted, procs, fails, XP, and the gain or loss at market prices — on the right edge
/// of the screen from the first craft until the session ends (Settings → Crafting overlay). It also says whether the
/// recipe being crafted pays on average. Never takes the focus; the Recap button opens the sessions window.
/// </summary>
public partial class CraftOverlayWindow : Window
{
    private static readonly Brush Green = Frozen(0x3D, 0xD6, 0x8C), Red = Frozen(0xEF, 0x4D, 0x56), Dim = Frozen(0x6B, 0x75, 0x90);

    private readonly AppSettings? _settings;
    private bool _dragging;

    public CraftOverlayWindow(AppSettings? settings = null)
    {
        _settings = settings;
        InitializeComponent();
        // Drag the card anywhere; the place is kept for the next sessions.
        MouseLeftButtonDown += (_, e) =>
        {
            if (e.ButtonState != System.Windows.Input.MouseButtonState.Pressed) return;
            // Crossing to a screen with another scaling resizes the card, and a resize puts it back where the settings
            // say: not while it is in the hand.
            _dragging = true;
            try { DragMove(); }
            finally { _dragging = false; }
            if (_settings is null) return;
            _settings.CraftOverlayLeft = Left;
            _settings.CraftOverlayTop = Top;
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
    public void Update(CraftSession? session, MarketValues values, long nowMs)
    {
        if (session is null)
        {
            if (IsVisible) Hide();
            return;
        }
        values.Want(session.Crafts.Select(c => c.RecipeId), []);
        Fill(session, values.Totals(session.Crafts), nowMs - session.StartedAt.ToUnixTimeMilliseconds());
        Worth(session.Crafts.Count > 0 ? values.Recipe(session.Crafts[^1].RecipeId) : null);
        if (!IsVisible) Show();
    }

    /// <summary>The card's numbers (the render tool calls this alone).</summary>
    public void Fill(CraftSession session, CraftTotals t, long elapsedMs)
    {
        var text = UiText.Current;
        ClockText.Text = Format.ClockShort(Math.Max(0, elapsedMs));
        CountText.Text = t.Count.ToString();
        ProcText.Text = t.Procs.ToString();
        ProcLabel.Text = t.Count > 0 ? $"{text.CraftProcs} · {100.0 * t.Procs / t.Count:0} %" : text.CraftProcs;
        FailText.Text = t.Fails.ToString();
        FailText.Foreground = t.Fails > 0 ? Red : Dim;
        XpText.Text = "+" + t.Xp.ToString("N0", System.Globalization.CultureInfo.InvariantCulture).Replace(',', ' ');
        var priced = t.Count - t.Unpriced;
        if (priced == 0)
        {
            NetText.Text = "—";
            NetText.Foreground = Dim;
            MoneyText.Text = text.CraftNoPrices;
            return;
        }
        NetText.Text = (t.Net >= 0 ? "+" : "−") + Format.Compact(Math.Abs(t.Net));
        NetText.Foreground = t.Net >= 0 ? Green : Red;
        MoneyText.Text = string.Format(text.CraftMoney, Format.Compact(t.Cost), Format.Compact(t.Value))
                         + (t.Unpriced > 0 ? " · " + string.Format(text.CraftUnpriced, t.Unpriced) : "");
    }

    /// <summary>
    /// The verdict on the recipe crafted last: what one attempt wins or loses on average, with the site's success and
    /// proc rates and the market prices of the moment. Hidden while the site has no margin for it.
    /// </summary>
    public void Worth(RecipeValue? recipe)
    {
        if (recipe?.Margin is not { } margin)
        {
            WorthBox.Visibility = Visibility.Collapsed;
            return;
        }
        var text = UiText.Current;
        var good = margin >= 0;
        WorthBox.Visibility = Visibility.Visible;
        WorthBox.Background = good ? GreenFill : RedFill;
        WorthBox.BorderBrush = good ? GreenLine : RedLine;
        RecipeText.Text = recipe.Name ?? "";
        WorthText.Text = good ? text.CraftWorth : text.CraftNotWorth;
        WorthText.Foreground = good ? Green : Red;
        WorthDetail.Text = string.Format(text.CraftExpected, (good ? "+" : "−") + Format.Compact(Math.Abs(margin)));
        var fail = Math.Max(0, 1 - (recipe.PNormal ?? 1) - (recipe.PCombo ?? 0));
        WorthRates.Text = recipe.PNormal is null ? "" : string.Format(text.CraftRates, $"{100 * (recipe.PCombo ?? 0):0}", $"{100 * fail:0}");
    }

    private void Recap_Click(object sender, RoutedEventArgs e) => AppHost.Current.ShowActivity();

    private static readonly Brush GreenFill = Frozen(0x3D, 0xD6, 0x8C, 0x1F), GreenLine = Frozen(0x3D, 0xD6, 0x8C, 0x70),
        RedFill = Frozen(0xEF, 0x4D, 0x56, 0x1F), RedLine = Frozen(0xEF, 0x4D, 0x56, 0x70);

    /// <summary>UI placement: the card shows sample numbers so that it can be dragged outside a session.</summary>
    public void SetPlacing(bool on)
    {
        if (on)
        {
            Fill(new CraftSession(DateTimeOffset.Now, 0, []), new CraftTotals(12, 3, 1, 4_800, 0, 0, 12), 95_000);
            Worth(null);
            Show();
        }
        else Hide();
    }

    /// <summary>Right edge of the primary screen, a third of the way down.</summary>
    public void Place()
    {
        if (_dragging) return;
        var area = SystemParameters.WorkArea;
        if (_settings is { CraftOverlayLeft: { } left, CraftOverlayTop: { } top })
        {
            // Where it was dragged to, pulled back inside the screens if they changed since.
            Left = Math.Clamp(left, SystemParameters.VirtualScreenLeft, SystemParameters.VirtualScreenLeft + SystemParameters.VirtualScreenWidth - ActualWidth);
            Top = Math.Clamp(top, SystemParameters.VirtualScreenTop, SystemParameters.VirtualScreenTop + SystemParameters.VirtualScreenHeight - ActualHeight);
            return;
        }
        Left = area.Right - ActualWidth - 6;
        Top = area.Top + area.Height * 0.30;
    }

    private static Brush Frozen(byte r, byte g, byte b, byte a = 0xFF)
    {
        var brush = new SolidColorBrush(Color.FromArgb(a, r, g, b));
        brush.Freeze();
        return brush;
    }
}
