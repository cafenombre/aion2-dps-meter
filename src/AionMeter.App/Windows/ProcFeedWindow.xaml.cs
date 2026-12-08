using System.Windows;
using System.Windows.Media;
using AionMeter.App.Services;
using AionMeter.Core.Combat;

namespace AionMeter.App.Windows;

/// <summary>
/// The live feed of what the recap counts afterwards: a theostone going off — the local player's, in PvE as in PvP, or
/// another player's on them — and the controls the local player has running on other players, with the time left
/// (Settings → Theostone and control feed). Click-through and never activated.
/// </summary>
public partial class ProcFeedWindow : Window
{
    /// <summary>More lines than this would cover the fight; the newest are kept.</summary>
    private const int MaxLines = 4;

    public sealed record Line(string Tag, string Title, string Detail, string Clock, Brush Accent);

    private readonly CardPlacement _card;

    public ProcFeedWindow(AppSettings? settings = null)
    {
        InitializeComponent();
        // Under the crowd control card, which sits under the middle of the screen.
        _card = new CardPlacement(this, () => (settings?.ProcFeedX, settings?.ProcFeedTop),
            settings is null ? null : (x, top) => { settings.ProcFeedX = x; settings.ProcFeedTop = top; settings.Save(); },
            area => area.Top + area.Height * 0.62 + 104);
    }

    /// <summary>UI placement: the feed shows sample lines and can be dragged; leaving the mode hides it again.</summary>
    public void SetPlacing(bool on, Func<int, string> skillName)
    {
        _card.SetPlacing(on);
        if (on)
        {
            Fill(
            [
                new ProcNotice(0, false, ControlKind.Theostone, 30000211, "", 4_000),
                new ProcNotice(200, true, ControlKind.Theostone, 30000231, "", 4_200),
            ], 600, skillName);
            Show();
        }
        else Hide();
    }

    /// <summary>Back where the settings say (after a reset of the places).</summary>
    public void Place() => _card.Place();

    /// <summary>Shows the lines of now, or hides the window when there is none.</summary>
    public void Update(IReadOnlyList<ProcNotice>? notices, long nowMs, Func<int, string> skillName)
    {
        if (notices is not { Count: > 0 })
        {
            if (IsVisible) Hide();
            return;
        }
        Fill(notices, nowMs, skillName);
        if (!IsVisible) Show();
    }

    /// <summary>The lines alone (the render tool calls this).</summary>
    public void Fill(IReadOnlyList<ProcNotice> notices, long nowMs, Func<int, string> skillName) =>
        Lines.ItemsSource = notices.Skip(Math.Max(0, notices.Count - MaxLines)).Select(n => LineFor(n, nowMs, skillName)).ToList();

    private static Line LineFor(ProcNotice n, long nowMs, Func<int, string> skillName)
    {
        var t = UiText.Current;
        var skill = n.SkillCode != 0 ? skillName(n.SkillCode) : "";
        if (n.Kind == ControlKind.Theostone)
        {
            // "Theostone: Bargott's Ember" → the tag says theostone already
            var at = skill.IndexOf(": ", StringComparison.Ordinal);
            var stone = at >= 0 ? skill[(at + 2)..] : skill;
            var detail = n.Received
                ? n.Other.Length > 0 ? string.Format(t.ProcOnYouFrom, n.Other) : t.ProcOnYou
                : n.Other.Length > 0 ? "→ " + n.Other : t.ProcYours;
            return new Line("✦ " + t.ControlName(ControlKind.Theostone).ToUpperInvariant(), stone, detail, "", n.Received ? Red : Gold);
        }
        var left = Math.Max(0, n.EndMs - nowMs) / 1000.0;
        return new Line(t.ControlName(n.Kind).ToUpperInvariant(), "→ " + n.Other, skill,
            left.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture), Green);
    }

    private static readonly Brush Gold = Frozen(0xF5, 0xC5, 0x42);
    private static readonly Brush Red = Frozen(0xEF, 0x4D, 0x56);
    private static readonly Brush Green = Frozen(0x3D, 0xD6, 0x8C);

    private static Brush Frozen(byte r, byte g, byte b)
    {
        var brush = new SolidColorBrush(Color.FromRgb(r, g, b));
        brush.Freeze();
        return brush;
    }
}
