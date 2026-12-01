using System.Text.Json;
using System.Text.Json.Serialization;
using AionMeter.Core.Combat;

namespace AionMeter.Core.Storage;

/// <summary>A saved player-versus-player session and the file it lives in.</summary>
public sealed record SavedPvp(string Path, PvpSession Session);

/// <summary>Every finished player-versus-player session is one small JSON file, like the fights beside them.</summary>
public sealed class PvpStore
{
    private static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = false,
        Converters = { new JsonStringEnumConverter() },
    };

    public PvpStore(string directory)
    {
        Directory = directory;
        System.IO.Directory.CreateDirectory(directory);
    }

    public string Directory { get; }

    /// <summary>Raised after a session is saved or deleted.</summary>
    public event Action? Changed;

    public string Save(PvpSession session)
    {
        var who = session.Opponents.Count > 0 ? session.Opponents[0] : "pvp";
        var safe = new string(who.Select(c => char.IsLetterOrDigit(c) ? c : '_').ToArray());
        var path = System.IO.Path.Combine(Directory, $"{session.StartedAt.ToLocalTime():yyyyMMdd_HHmmss}_{safe}.json");
        var tmp = path + ".tmp";
        File.WriteAllText(tmp, JsonSerializer.Serialize(session, Json));
        File.Move(tmp, path, overwrite: true);
        Changed?.Invoke();
        return path;
    }

    /// <summary>Newest first. A file that does not read (half-written, older format) is skipped.</summary>
    public IReadOnlyList<SavedPvp> List(int max = 200)
    {
        var list = new List<SavedPvp>();
        foreach (var path in System.IO.Directory.EnumerateFiles(Directory, "*.json").OrderByDescending(p => p, StringComparer.Ordinal).Take(max))
        {
            try
            {
                if (JsonSerializer.Deserialize<PvpSession>(File.ReadAllText(path), Json) is { } session) list.Add(new SavedPvp(path, session));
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
