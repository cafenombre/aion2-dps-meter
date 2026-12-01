using System.IO;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json;
using AionMeter.Core.Combat;

namespace AionMeter.App.Services;

public sealed record RecipeOutput(int Id, string? Name, int Qty, double? Price, bool Floor);

/// <summary>What one attempt of a recipe costs and gives at market prices.</summary>
/// <param name="Margin">What one attempt wins or loses on average at the site's rates (sales after fees, minus the materials).</param>
/// <param name="PNormal">Chance of the normal result, as the site counts it.</param>
/// <param name="PCombo">Chance of the proc.</param>
public sealed record RecipeValue(string? Name, string Category, int Mastery, double? Cost, RecipeOutput? Normal, RecipeOutput? Combo,
    double? Margin = null, double? PNormal = null, double? PCombo = null);

public sealed record ItemValue(string Name, string Grade, double? Price);

/// <summary>Counts and money for a set of crafts (a session, or one recipe of it).</summary>
/// <param name="Unpriced">Crafts left out of the money because a price was missing.</param>
public sealed record CraftTotals(int Count, int Procs, int Fails, long Xp, double Cost, double Value, int Unpriced)
{
    public double Net => Value - Cost;
}

/// <summary>
/// Market values from a companion site (its <c>/craft/valeurs</c>): the cost of a craft attempt, what its normal and
/// proc products sell for, and the price of gathered items. Asked for in the background, kept ten minutes; until an
/// answer comes the numbers are simply missing. The meter ships without such a site: with no address in the settings
/// (<see cref="AppSettings.CompanionSiteUrl"/>) nothing is asked and nothing is sent.
/// </summary>
public sealed class MarketValues : IDisposable
{
    private static readonly TimeSpan MaxAge = TimeSpan.FromMinutes(10);
    private static readonly JsonSerializerOptions Json = new() { PropertyNameCaseInsensitive = true };

    private sealed record Answer(double Fee, Dictionary<string, RecipeValue>? Recipes, Dictionary<string, ItemValue>? Items);

    private readonly HttpClient _http = new() { Timeout = TimeSpan.FromSeconds(15) };
    private readonly object _gate = new();
    private readonly Dictionary<int, RecipeValue> _recipes = new();
    private readonly Dictionary<int, ItemValue> _items = new();
    private readonly Dictionary<int, DateTime> _askedRecipes = new(), _askedItems = new();
    private bool _busy;

    public MarketValues(string? url = null)
    {
        BaseUrl = Clean(url) ?? ReadUploaderUrl();
        _http.DefaultRequestHeaders.UserAgent.ParseAdd("AION2DpsMeter");
    }

    /// <summary>The companion site, or null when none is set up.</summary>
    public string? BaseUrl { get; private set; }

    /// <summary>A new address from the settings: what was known came from the old one and is forgotten.</summary>
    public void SetUrl(string? url)
    {
        var next = Clean(url) ?? ReadUploaderUrl();
        if (next == BaseUrl) return;
        lock (_gate)
        {
            BaseUrl = next;
            _recipes.Clear();
            _items.Clear();
            _askedRecipes.Clear();
            _askedItems.Clear();
        }
        Updated?.Invoke();
    }

    private static string? Clean(string? url) => url is { Length: > 8 } s && s.StartsWith("https://") ? s.TrimEnd('/') : null;

    /// <summary>The market's cut of a sale (tax and listing fee), as the site counts it.</summary>
    public double Fee { get; private set; } = 0.12;

    /// <summary>Raised on a worker thread when new values arrived.</summary>
    public event Action? Updated;

    public RecipeValue? Recipe(int id)
    {
        lock (_gate) return _recipes.GetValueOrDefault(id);
    }

    public ItemValue? Item(int id)
    {
        lock (_gate) return _items.GetValueOrDefault(id);
    }

    /// <summary>Asks for what is not known yet, or has grown old. Returns at once; <see cref="Updated"/> follows.</summary>
    public void Want(IEnumerable<int> recipes, IEnumerable<int> items)
    {
        if (BaseUrl is null) return;
        List<int> r, i;
        lock (_gate)
        {
            var now = DateTime.UtcNow;
            r = recipes.Distinct().Where(id => !_askedRecipes.TryGetValue(id, out var at) || now - at > MaxAge).ToList();
            i = items.Distinct().Where(id => !_askedItems.TryGetValue(id, out var at) || now - at > MaxAge).ToList();
            if ((r.Count == 0 && i.Count == 0) || _busy) return;
            _busy = true;
            foreach (var id in r) _askedRecipes[id] = now;
            foreach (var id in i) _askedItems[id] = now;
        }
        _ = Task.Run(() => FetchAsync(r, i));
    }

    /// <summary>The same, waited for (the end of a session, off the UI thread).</summary>
    public async Task EnsureAsync(IEnumerable<int> recipes, IEnumerable<int> items)
    {
        if (BaseUrl is null) return;
        List<int> r, i;
        lock (_gate)
        {
            r = recipes.Distinct().Where(id => !_recipes.ContainsKey(id)).ToList();
            i = items.Distinct().Where(id => !_items.ContainsKey(id)).ToList();
        }
        if (r.Count > 0 || i.Count > 0) await FetchAsync(r, i, keepBusy: true).ConfigureAwait(false);
    }

    private async Task FetchAsync(List<int> recipes, List<int> items, bool keepBusy = false)
    {
        try
        {
            var url = $"{BaseUrl}/craft/valeurs?recettes={string.Join(',', recipes)}&objets={string.Join(',', items)}";
            var answer = await _http.GetFromJsonAsync<Answer>(url, Json).ConfigureAwait(false);
            if (answer is null) return;
            lock (_gate)
            {
                Fee = answer.Fee;
                foreach (var (id, v) in answer.Recipes ?? new()) _recipes[int.Parse(id)] = v;
                foreach (var (id, v) in answer.Items ?? new()) _items[int.Parse(id)] = v;
            }
            Updated?.Invoke();
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException or JsonException or FormatException)
        {
            Log.Info($"Market values not available: {e.Message}");
        }
        finally
        {
            if (!keepBusy) lock (_gate) _busy = false;
        }
    }

    /// <summary>Sends one XP reading to the site's profession calculator. True when the site accepted it.</summary>
    public async Task<bool> PostXpAsync(int recipe, int level, int xp)
    {
        if (BaseUrl is null) return false;
        try
        {
            using var response = await _http.PostAsJsonAsync($"{BaseUrl}/craft/xp", new { recipe, level, xp }).ConfigureAwait(false);
            return response.IsSuccessStatusCode;
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException)
        {
            Log.Info($"XP reading not sent: {e.Message}");
            return false;
        }
    }

    /// <summary>Counts and money of some crafts. A failure costs its materials and gives nothing.</summary>
    public CraftTotals Totals(IEnumerable<CraftRecord> crafts)
    {
        int count = 0, procs = 0, fails = 0, unpriced = 0;
        long xp = 0;
        double cost = 0, value = 0;
        foreach (var c in crafts)
        {
            count++;
            xp += c.Xp;
            if (c.IsProc) procs++;
            if (c.IsFail) fails++;
            var r = Recipe(c.RecipeId);
            var output = c.IsFail ? null : c.IsProc ? r?.Combo ?? r?.Normal : r?.Normal;
            if (r?.Cost is not { } attempt || (!c.IsFail && output?.Price is null))
            {
                unpriced++;
                continue;
            }
            cost += attempt;
            if (output is { Price: { } price }) value += price * output.Qty * (1 - Fee);
        }
        return new CraftTotals(count, procs, fails, xp, cost, value, unpriced);
    }

    /// <summary>The uploader of the companion site keeps its address beside its token; the token is not read.</summary>
    private static string? ReadUploaderUrl()
    {
        try
        {
            var path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "AionMeterUploader", "config.json");
            if (!File.Exists(path)) return null;
            using var doc = JsonDocument.Parse(File.ReadAllText(path));
            return doc.RootElement.TryGetProperty("url", out var url) ? Clean(url.GetString()) : null;
        }
        catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    public void Dispose() => _http.Dispose();
}
