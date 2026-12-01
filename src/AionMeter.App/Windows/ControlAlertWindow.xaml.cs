using System.Windows;
using System.Windows.Interop;
using AionMeter.App.Services;
using AionMeter.Core.Combat;

namespace AionMeter.App.Windows;

/// <summary>
/// "STUNNED · 2.4 s": a card under the middle of the screen while another player's stun, knockdown, root, silence or
/// blind runs on the local character (Settings → Crowd control alert). Click-through and never activated.
/// </summary>
public partial class ControlAlertWindow : Window
{
    private const double BarWidth = 300;

    public ControlAlertWindow()
    {
        InitializeComponent();
        SourceInitialized += (_, _) =>
        {
            var hwnd = new WindowInteropHelper(this).Handle;
            NativeMethods.SetExStyle(hwnd, NativeMethods.WS_EX_NOACTIVATE | NativeMethods.WS_EX_TOOLWINDOW | NativeMethods.WS_EX_TRANSPARENT);
        };
        SizeChanged += (_, _) => Place();
    }

    /// <summary>Shows the card for the control running now, or hides it.</summary>
    public void Update(ActiveControl? control, long nowMs, string skillName)
    {
        if (control is not { } c)
        {
            if (IsVisible) Hide();
            return;
        }
        Fill(c, nowMs, skillName);
        if (!IsVisible) Show();
    }

    /// <summary>The card's text and what is left of the control (the render tool calls this alone).</summary>
    public void Fill(ActiveControl c, long nowMs, string skillName)
    {
        var left = Math.Max(0, c.EndMs - nowMs);
        var total = Math.Max(1, c.EndMs - c.StartMs);
        KindText.Text = UiText.Current.ControlName(c.Kind).ToUpperInvariant();
        ClockText.Text = (left / 1000.0).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture);
        SourceText.Text = c.SkillCode != 0 ? $"{skillName} · {c.Other}" : c.Other;
        Bar.Width = BarWidth * Math.Clamp(left / (double)total, 0, 1);
    }

    /// <summary>Under the middle of the primary screen: near the character, clear of the game's own toasts above.</summary>
    private void Place()
    {
        var area = SystemParameters.WorkArea;
        Left = area.Left + (area.Width - ActualWidth) / 2;
        Top = area.Top + area.Height * 0.62;
    }
}
