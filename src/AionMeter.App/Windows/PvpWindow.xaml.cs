using System.Diagnostics;
using System.Windows;
using System.Windows.Media;
using AionMeter.App.Services;
using AionMeter.Core;
using AionMeter.Core.Combat;
using AionMeter.Core.Storage;

namespace AionMeter.App.Windows;

/// <summary>
/// The crowd control recap: every saved player-versus-player session, and for the one picked the time spent under
/// control, the totals per kind in both directions, and the effects in order.
/// </summary>
public partial class PvpWindow : Window
{
    private static UiText T => UiText.Current;
    private readonly MeterService _meter;
    private readonly Controls.DragAnywhere _drag;
    private SavedPvp? _shown;

    public sealed record SessionItem(SavedPvp Saved, string Title, string Meta, string Controlled);
    public sealed record TotalItem(string Kind, string Count, string Time, Brush Brush);
    public sealed record EntryItem(string At, string Arrow, Brush ArrowBrush, string Kind, Brush KindBrush, string Skill, string Other,
        string Note, string Time, Brush RowBg);

    public PvpWindow(MeterService meter)
    {
        _meter = meter;
        InitializeComponent();
        _drag = Controls.DragAnywhere.Attach(this);
        Loaded += (_, _) => Reload();
        _meter.Pvp.Changed += OnStoreChanged;
        Closed += (_, _) => _meter.Pvp.Changed -= OnStoreChanged;
    }

    private void OnStoreChanged() => Dispatcher.BeginInvoke(Reload);

    public void Reload()
    {
        var keep = _shown?.Path;
        var items = _meter.Pvp.List().Select(ItemFor).ToList();
        Sessions.ItemsSource = items;
        CountText.Text = items.Count.ToString();
        Sessions.SelectedItem = items.FirstOrDefault(i => i.Saved.Path == keep) ?? items.FirstOrDefault();
        if (items.Count == 0) Show(null);
    }

    private static SessionItem ItemFor(SavedPvp saved)
    {
        var s = saved.Session;
        var title = s.Opponents.Count == 0 ? "PvP" : string.Join(", ", s.Opponents.Take(3)) + (s.Opponents.Count > 3 ? $" +{s.Opponents.Count - 3}" : "");
        var meta = $"{s.StartedAt.ToLocalTime():dd.MM HH:mm} · {Format.ClockShort(s.DurationMs)}" + (s.SelfName.Length > 0 ? $" · {s.SelfName}" : "");
        return new SessionItem(saved, title, meta, Seconds(s.HardControlMs(received: true)));
    }

    private void Show(SavedPvp? saved)
    {
        _shown = saved;
        Detail.Visibility = saved is null ? Visibility.Collapsed : Visibility.Visible;
        EmptyText.Visibility = saved is null ? Visibility.Visible : Visibility.Collapsed;
        if (saved is null) return;
        var s = saved.Session;
        DetailTitle.Text = (s.SelfName.Length > 0 ? s.SelfName : T.PvpYou) + "  vs  " + string.Join(", ", s.Opponents);
        DetailMeta.Text = $"{s.StartedAt.ToLocalTime():dd.MM.yyyy HH:mm:ss} · {Format.ClockPrecise(s.DurationMs)}" + (s.Zone is { Length: > 0 } z ? $" · {_meter.DisplayZone(z)}" : "");
        ReceivedTime.Text = Seconds(s.HardControlMs(received: true));
        DealtTime.Text = Seconds(s.HardControlMs(received: false));
        ReceivedTotals.ItemsSource = s.Totals(received: true).Select(TotalFor).ToList();
        DealtTotals.ItemsSource = s.Totals(received: false).Select(TotalFor).ToList();
        var debuffs = ShowDebuffs.IsChecked == true;
        Entries.ItemsSource = s.Entries.Where(e => debuffs || e.Kind != ControlKind.Debuff).OrderBy(e => e.StartMs)
            .Select(e => EntryFor(e, s.StartedAt.ToUnixTimeMilliseconds())).ToList();
    }

    private static TotalItem TotalFor(ControlTotal t) => new(
        T.ControlName(t.Kind) + (t.Broken > 0 ? $"  ({string.Format(T.PvpBrokenCount, t.Broken)})" : ""),
        $"×{t.Count}", t.Kind == ControlKind.Theostone ? "" : Seconds(t.TotalMs), KindBrush(t.Kind));

    private EntryItem EntryFor(ControlEntry e, long startMs)
    {
        var note = e.Broken
            ? e.BrokenBySkill != 0 ? string.Format(T.PvpBrokenBy, _meter.Data.SkillName(e.BrokenBySkill)) : T.PvpBroken
            : e.ActualMs < 0 ? T.PvpEndNotSeen : "";
        if (e.Kind == ControlKind.Theostone) note = "";
        var planned = e.ActualMs >= 0 && Math.Abs(e.ActualMs - e.PlannedMs) > 300 ? $" / {Seconds(e.PlannedMs)}" : "";
        return new EntryItem(
            "+" + Format.ClockPrecise(e.StartMs - startMs),
            e.Received ? "" : "",
            e.Received ? Red : Green,
            T.ControlName(e.Kind), KindBrush(e.Kind),
            e.SkillCode != 0 ? _meter.Data.SkillName(e.SkillCode) : "—",
            T.PlayerLabel(e.Other, e.OtherClass),
            note,
            e.Kind == ControlKind.Theostone ? "" : Seconds(e.CountedMs) + planned,
            e.Received && ControlCatalog.IsHard(e.Kind) ? HardRow : Brushes.Transparent);
    }

    private static string Seconds(long ms) => (ms / 1000.0).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + " s";

    private static readonly Brush Red = Frozen(0xFF, 0xEF, 0x4D, 0x56);
    private static readonly Brush Green = Frozen(0xFF, 0x3D, 0xD6, 0x8C);
    private static readonly Brush Amber = Frozen(0xFF, 0xF5, 0xB5, 0x44);
    private static readonly Brush Gold = Frozen(0xFF, 0xF5, 0xC5, 0x42);
    private static readonly Brush Dim = Frozen(0xFF, 0xA3, 0xAC, 0xBF);
    private static readonly Brush HardRow = Frozen(0x1E, 0xEF, 0x4D, 0x56);

    private static Brush KindBrush(ControlKind kind) =>
        ControlCatalog.IsHard(kind) ? Red : kind == ControlKind.Debuff ? Dim : kind == ControlKind.Theostone ? Gold : Amber;

    private static Brush Frozen(byte a, byte r, byte g, byte b)
    {
        var brush = new SolidColorBrush(Color.FromArgb(a, r, g, b));
        brush.Freeze();
        return brush;
    }

    private void Sessions_SelectionChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e) =>
        Show((Sessions.SelectedItem as SessionItem)?.Saved);

    private void ShowDebuffs_Click(object sender, RoutedEventArgs e) => Show(_shown);

    private void Delete_Click(object sender, RoutedEventArgs e)
    {
        if (_shown is null) return;
        try
        {
            _meter.Pvp.Delete(_shown.Path);
        }
        catch (Exception ex) when (ex is System.IO.IOException or UnauthorizedAccessException)
        {
            Log.Error("Deleting PvP session failed", ex);
        }
    }

    private void OpenFolder_Click(object sender, RoutedEventArgs e) =>
        Process.Start(new ProcessStartInfo("explorer.exe", _meter.Pvp.Directory) { UseShellExecute = true });

    private void Refresh_Click(object sender, RoutedEventArgs e) => Reload();

    private void Close_Click(object sender, RoutedEventArgs e) => Close();
}
