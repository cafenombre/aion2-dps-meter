using System.Windows;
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

    private readonly CardPlacement _card;

    public ControlAlertWindow(AppSettings? settings = null)
    {
        InitializeComponent();
        // Under the middle of the primary screen: near the character, clear of the game's own toasts above.
        _card = new CardPlacement(this, () => (settings?.ControlAlertX, settings?.ControlAlertTop),
            settings is null ? null : (x, top) => { settings.ControlAlertX = x; settings.ControlAlertTop = top; settings.Save(); },
            area => area.Top + area.Height * 0.62);
    }

    /// <summary>UI placement: the card shows a sample and can be dragged; leaving the mode hides it again.</summary>
    public void SetPlacing(bool on)
    {
        _card.SetPlacing(on);
        if (on)
        {
            Fill(new ActiveControl(ControlKind.Stun, 0, UiText.Current.ControlAlert, 0, 3_000), 600, "");
            Show();
        }
        else Hide();
    }

    /// <summary>Back where the settings say (after a reset of the places).</summary>
    public void Place() => _card.Place();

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
}
