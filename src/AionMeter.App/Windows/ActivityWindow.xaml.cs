using System.Windows;
using System.Windows.Media;
using AionMeter.App.Services;
using AionMeter.Core;
using AionMeter.Core.Combat;
using AionMeter.Core.Storage;

namespace AionMeter.App.Windows;

/// <summary>
/// The crafting and gathering recap: every saved session, and for the one picked its totals and a line per recipe or
/// per resource, with money at the market prices of the moment the window is open (not of the day of the session).
/// </summary>
public partial class ActivityWindow : Window
{
    private static UiText T => UiText.Current;
    private readonly MeterService _meter;
    private readonly Controls.DragAnywhere _drag;
    private SessionItem? _shown;

    public sealed record SessionItem(string Path, CraftSession? Craft, GatherSession? Gather, string Title, string Meta, string Money, Brush MoneyBrush);
    public sealed record Tile(string Value, string Label, Brush Brush);
    public sealed record Line(string Name, string A, string B, string C, string D, string E, string F, Brush NameBrush, Brush CellBrush, Brush LastBrush);

    public ActivityWindow(MeterService meter)
    {
        _meter = meter;
        InitializeComponent();
        _drag = Controls.DragAnywhere.Attach(this);
        Loaded += (_, _) => Reload();
        _meter.Crafts.Changed += OnChanged;
        _meter.Gathers.Changed += OnChanged;
        _meter.Values.Updated += OnChanged;
        Closed += (_, _) =>
        {
            _meter.Crafts.Changed -= OnChanged;
            _meter.Gathers.Changed -= OnChanged;
            _meter.Values.Updated -= OnChanged;
        };
    }

    private void OnChanged() => Dispatcher.BeginInvoke(Reload);

    public void Reload()
    {
        var crafts = _meter.Crafts.List();
        var gathers = _meter.Gathers.List();
        // Prices are asked for once per reload; the answer raises Updated, which reloads with them.
        _meter.Values.Want(
            crafts.SelectMany(c => c.Session.Crafts.Select(x => x.RecipeId)),
            gathers.SelectMany(g => g.Session.Gathers.Select(x => x.ItemCode)));
        var items = crafts.Select(CraftItem).Concat(gathers.Select(GatherItem)).OrderByDescending(i => System.IO.Path.GetFileName(i.Path), StringComparer.Ordinal).ToList();
        var keep = _shown?.Path;
        Sessions.ItemsSource = items;
        CountText.Text = items.Count.ToString();
        Sessions.SelectedItem = items.FirstOrDefault(i => i.Path == keep) ?? items.FirstOrDefault();
        if (items.Count == 0) Show(null);
    }

    private SessionItem CraftItem(Saved<CraftSession> saved)
    {
        var s = saved.Session;
        var t = _meter.Values.Totals(s.Crafts);
        var priced = t.Count > t.Unpriced;
        return new SessionItem(saved.Path, s, null,
            string.Format(T.ActivityCraftTitle, s.Crafts.Count),
            $"{s.StartedAt.ToLocalTime():dd.MM HH:mm} · {Format.ClockShort(s.DurationMs)} · {string.Format(T.ActivityProcsShort, s.Procs)}",
            priced ? Signed(t.Net) : "", t.Net >= 0 ? Green : Red);
    }

    private SessionItem GatherItem(Saved<GatherSession> saved)
    {
        var s = saved.Session;
        var value = GatherValue(s.Gathers, out var unpriced);
        return new SessionItem(saved.Path, null, s,
            string.Format(T.ActivityGatherTitle, s.Units),
            $"{s.StartedAt.ToLocalTime():dd.MM HH:mm} · {Format.ClockShort(s.DurationMs)} · {string.Format(T.ActivityFailsShort, s.Fails)}",
            unpriced < s.Gathers.Count(g => !g.IsFail) || value > 0 ? Format.Compact(value) : "", Gold);
    }

    private double GatherValue(IEnumerable<GatherRecord> gathers, out int unpriced)
    {
        double value = 0;
        unpriced = 0;
        foreach (var g in gathers.Where(g => !g.IsFail))
        {
            if (_meter.Values.Item(g.ItemCode)?.Price is { } price) value += price * g.Units;
            else unpriced++;
        }
        return value;
    }

    private void Show(SessionItem? item)
    {
        _shown = item;
        Detail.Visibility = item is null ? Visibility.Collapsed : Visibility.Visible;
        EmptyText.Visibility = item is null ? Visibility.Visible : Visibility.Collapsed;
        if (item?.Craft is { } craft) ShowCraft(craft);
        else if (item?.Gather is { } gather) ShowGather(gather);
    }

    private void ShowCraft(CraftSession s)
    {
        var t = _meter.Values.Totals(s.Crafts);
        var priced = t.Count > t.Unpriced;
        DetailTitle.Text = T.ActivityCrafting;
        DetailMeta.Text = $"{s.StartedAt.ToLocalTime():dd.MM.yyyy HH:mm:ss} · {Format.ClockPrecise(s.DurationMs)}";
        Tiles.ItemsSource = new[]
        {
            new Tile(t.Count.ToString(), T.CraftCrafted, Text),
            new Tile($"{t.Procs}", $"{T.CraftProcs} · {Percent(t.Procs, t.Count)}", Green),
            new Tile($"{t.Fails}", T.CraftFails, t.Fails > 0 ? Red : Dim),
            new Tile("+" + Number(t.Xp), "XP", Text),
            new Tile(priced ? Signed(t.Net) : "—", T.CraftNet, !priced ? Dim : t.Net >= 0 ? Green : Red),
        };
        NoteText.Text = (priced ? string.Format(T.CraftMoney, Format.Compact(t.Cost), Format.Compact(t.Value)) + ". " : "")
                        + T.ActivityPriceNote + (t.Unpriced > 0 ? " " + string.Format(T.CraftUnpriced, t.Unpriced) + "." : "");
        Header.Content = new Line(T.ActivityRecipe, T.CraftCrafted, T.CraftProcs, T.CraftFails, "XP", T.ActivityCost, T.CraftNet, Dim, Dim, Dim);
        Lines.ItemsSource = s.Crafts.GroupBy(c => c.RecipeId).Select(g =>
        {
            var r = _meter.Values.Totals(g);
            var known = r.Count > r.Unpriced;
            return new Line(_meter.Values.Recipe(g.Key)?.Name ?? $"#{g.Key}", r.Count.ToString(), $"{r.Procs} ({Percent(r.Procs, r.Count)})", r.Fails.ToString(),
                Number(r.Xp), known ? Format.Compact(r.Cost) : "—", known ? Signed(r.Net) : "—", Text, TextDim, !known ? Dim : r.Net >= 0 ? Green : Red);
        }).ToList();
    }

    private void ShowGather(GatherSession s)
    {
        var value = GatherValue(s.Gathers, out var unpriced);
        DetailTitle.Text = T.ActivityGathering;
        DetailMeta.Text = $"{s.StartedAt.ToLocalTime():dd.MM.yyyy HH:mm:ss} · {Format.ClockPrecise(s.DurationMs)} · {string.Format(T.ActivityAttempts, s.Gathers.Count)}";
        Tiles.ItemsSource = new[]
        {
            new Tile(s.Units.ToString(), T.ActivityUnits, Text),
            new Tile(s.Fails.ToString(), $"{T.CraftFails} · {Percent(s.Fails, s.Gathers.Count)}", s.Fails > 0 ? Red : Dim),
            new Tile(s.Doubles.ToString(), T.ActivityDoubles, Green),
            new Tile(s.Upgrades.ToString(), T.ActivityUpgrades, Green),
            new Tile(value > 0 ? Format.Compact(value) : "—", T.ActivityValue, value > 0 ? Gold : Dim),
        };
        NoteText.Text = T.ActivityGatherNote + (unpriced > 0 ? " " + string.Format(T.ActivityUnpricedGathers, unpriced) : "");
        Header.Content = new Line(T.ActivityResource, T.ActivityAttemptsShort, T.ActivityUnits, T.ActivityDoubles, T.ActivityUpgrades, T.CraftFails, T.ActivityValue, Dim, Dim, Dim);
        Lines.ItemsSource = s.Gathers.GroupBy(g => g.ItemCode).Select(g =>
        {
            var item = _meter.Values.Item(g.Key);
            var units = g.Sum(x => x.Units);
            return new Line(item?.Name ?? $"#{g.Key}", g.Count().ToString(), units.ToString(), g.Count(x => !x.IsFail && x.Bonus > 0).ToString(),
                g.Count(x => x.Result == GatherRecord.Upgraded).ToString(), g.Count(x => x.IsFail).ToString(),
                item?.Price is { } p && units > 0 ? Format.Compact(p * units) : "—", Text, TextDim, Gold);
        }).ToList();
    }

    private static string Signed(double v) => (v >= 0 ? "+" : "−") + Format.Compact(Math.Abs(v));
    private static string Percent(int part, int of) => of > 0 ? $"{100.0 * part / of:0} %" : "0 %";
    private static string Number(long n) => n.ToString("N0", System.Globalization.CultureInfo.InvariantCulture).Replace(',', ' ');

    private static readonly Brush Red = Frozen(0xEF, 0x4D, 0x56), Green = Frozen(0x3D, 0xD6, 0x8C), Gold = Frozen(0xEC, 0xCB, 0x82),
        Dim = Frozen(0x6B, 0x75, 0x90), TextDim = Frozen(0xA3, 0xAC, 0xBF), Text = Frozen(0xF1, 0xE9, 0xD8);

    private static Brush Frozen(byte r, byte g, byte b)
    {
        var brush = new SolidColorBrush(Color.FromRgb(r, g, b));
        brush.Freeze();
        return brush;
    }

    /// <summary>Picks the newest gathering session (the render tool).</summary>
    public void SelectCraft() => Sessions.SelectedItem = (Sessions.ItemsSource as List<SessionItem>)?.FirstOrDefault(i => i.Craft is not null);

    /// <summary>Picks the newest gathering session (the render tool).</summary>
    public void SelectGather() => Sessions.SelectedItem = (Sessions.ItemsSource as List<SessionItem>)?.FirstOrDefault(i => i.Gather is not null);

    private void Sessions_SelectionChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e) => Show(Sessions.SelectedItem as SessionItem);

    private void Delete_Click(object sender, RoutedEventArgs e)
    {
        if (_shown is null) return;
        try
        {
            if (_shown.Craft is not null) _meter.Crafts.Delete(_shown.Path);
            else _meter.Gathers.Delete(_shown.Path);
        }
        catch (Exception ex) when (ex is System.IO.IOException or UnauthorizedAccessException)
        {
            Log.Error("Deleting session failed", ex);
        }
    }

    private void Refresh_Click(object sender, RoutedEventArgs e) => Reload();

    private void Close_Click(object sender, RoutedEventArgs e) => Close();
}
