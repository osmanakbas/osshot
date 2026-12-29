using System.Text.Json;

namespace osshot;

public sealed record HistoryItem(string FileName, DateTime Taken, string? SavedPath);

/// <summary>Keeps private copies of the last ten shots. Never deletes anything outside its own folder.</summary>
public sealed class History
{
    public const int Limit = 10;
    // Two UI processes can overlap (a toast still showing while the next shot is saved).
    readonly Mutex _mutex = new(false, @"Local\osshot.History");
    readonly struct Held(Mutex m) : IDisposable { public void Dispose() => m.ReleaseMutex(); }
    Held Lock() { try { _mutex.WaitOne(); } catch (AbandonedMutexException) { } return new Held(_mutex); }
    readonly string _dir = Path.Combine(Paths.Data, "history");
    string Index => Path.Combine(_dir, "index.json");

    public string PathOf(HistoryItem i) => Path.Combine(_dir, i.FileName);

    /// <summary>What the panel shows. A shot whose saved file the user deleted is left out; its private copy goes with the next shot.</summary>
    public List<HistoryItem> Items() => All().Where(i => !Deleted(i)).ToList();

    // A missing drive is not a deletion.
    static bool Deleted(HistoryItem i) => i.SavedPath != null && !File.Exists(i.SavedPath) && Directory.Exists(Path.GetPathRoot(i.SavedPath));

    List<HistoryItem> All()
    {
        using (Lock())
        {
            try
            {
                return (JsonSerializer.Deserialize<List<HistoryItem>>(File.ReadAllText(Index)) ?? [])
                    .Where(i => File.Exists(PathOf(i))).ToList();
            }
            catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException) { return []; }
        }
    }

    public void Add(byte[] png, DateTime taken, string? savedPath)
    {
        using (Lock())
        {
            Directory.CreateDirectory(_dir);
            var path = UniquePath(_dir, taken);
            File.WriteAllBytes(path, png);
            var all = All();
            all.Insert(0, new HistoryItem(Path.GetFileName(path), taken, savedPath));
            var keep = all.Where(i => !Deleted(i)).Take(Limit).ToList();
            foreach (var old in all.Except(keep))
                try { File.Delete(PathOf(old)); } catch (IOException) { }
            Write(keep);
        }
    }

    public void MarkSaved(HistoryItem item, string savedPath)
    {
        using (Lock()) Write(All().Select(i => i.FileName == item.FileName ? i with { SavedPath = savedPath } : i));
    }

    void Write(IEnumerable<HistoryItem> items) => File.WriteAllText(Index, JsonSerializer.Serialize(items.ToList()));

    public static string UniquePath(string dir, DateTime t)
    {
        var name = $"osshot {t:yyyy-MM-dd HH.mm.ss}";
        var path = Path.Combine(dir, name + ".png");
        for (int i = 2; File.Exists(path); i++) path = Path.Combine(dir, $"{name} ({i}).png");
        return path;
    }

    public static string SaveShot(byte[] png, DateTime t)
    {
        Directory.CreateDirectory(Paths.Shots);
        var path = UniquePath(Paths.Shots, t);
        File.WriteAllBytes(path, png);
        return path;
    }
}
