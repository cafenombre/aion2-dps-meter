using System.Text.Json;
using System.Text.Json.Serialization;

namespace AionMeter.Core.Storage;

/// <summary>A saved session and the file it lives in.</summary>
public sealed record Saved<T>(string Path, T Session);

/// <summary>One small JSON file per finished session (crafting, gathering), newest first when listed.</summary>
public sealed class SessionStore<T> where T : class
{
    private static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = false,
        Converters = { new JsonStringEnumConverter() },
    };

    private readonly Func<T, DateTimeOffset> _startedAt;

    public SessionStore(string directory, Func<T, DateTimeOffset> startedAt)
    {
        Directory = directory;
        _startedAt = startedAt;
        System.IO.Directory.CreateDirectory(directory);
    }

    public string Directory { get; }

    /// <summary>Raised after a session is saved or deleted.</summary>
    public event Action? Changed;

    public string Save(T session)
    {
        var path = System.IO.Path.Combine(Directory, $"{_startedAt(session).ToLocalTime():yyyyMMdd_HHmmss}.json");
        var tmp = path + ".tmp";
        File.WriteAllText(tmp, JsonSerializer.Serialize(session, Json));
        File.Move(tmp, path, overwrite: true);
        Changed?.Invoke();
        return path;
    }

    /// <summary>Newest first. A file that does not read (half-written, older format) is skipped.</summary>
    public IReadOnlyList<Saved<T>> List(int max = 200)
    {
        var list = new List<Saved<T>>();
        foreach (var path in System.IO.Directory.EnumerateFiles(Directory, "*.json").OrderByDescending(p => p, StringComparer.Ordinal).Take(max))
        {
            try
            {
                if (JsonSerializer.Deserialize<T>(File.ReadAllText(path), Json) is { } session) list.Add(new Saved<T>(path, session));
            }
            catch (Exception e) when (e is JsonException or IOException)
            {
            }
        }
        return list;
    }

    public void Delete(string path)
    {
        File.Delete(path);
        Changed?.Invoke();
    }
}
