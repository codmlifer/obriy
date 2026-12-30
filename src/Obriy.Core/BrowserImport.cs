using System.Text.Json;
using Microsoft.Data.Sqlite;

namespace Obriy.Core;

public sealed record ImportSource(string Id, string Browser, string Profile, string Folder, bool IsFirefox);

/// <summary>Закладка або папка (Url порожній) з іншого браузера.</summary>
public sealed record ImportedNode(string Title, string Url, List<ImportedNode> Children);

/// <summary>Читає закладки й історію інших браузерів. Їхніх файлів не змінює: базу історії спершу копіює.</summary>
public static class BrowserImport
{
    private static readonly (string Name, bool Roaming, string Path)[] Chromium =
    [
        ("Google Chrome", false, @"Google\Chrome\User Data"), ("Microsoft Edge", false, @"Microsoft\Edge\User Data"),
        ("Brave", false, @"BraveSoftware\Brave-Browser\User Data"), ("Vivaldi", false, @"Vivaldi\User Data"),
        ("Opera", true, @"Opera Software\Opera Stable"),
    ];

    public static List<ImportSource> Find(string local, string roaming)
    {
        var found = new List<ImportSource>();
        void Add(string browser, string profile, string folder, bool firefox) =>
            found.Add(new ImportSource(browser + "|" + Path.GetFileName(folder), browser, profile, folder, firefox));

        foreach (var (name, inRoaming, path) in Chromium)
        {
            var root = Path.Combine(inRoaming ? roaming : local, path);
            if (!Directory.Exists(root)) continue;
            var names = ProfileNames(root);
            foreach (var folder in Directory.EnumerateDirectories(root).Prepend(root))
                if (File.Exists(Path.Combine(folder, "Bookmarks")) || File.Exists(Path.Combine(folder, "History")))
                    Add(name, names.GetValueOrDefault(Path.GetFileName(folder), ""), folder, false);
        }
        var firefox = Path.Combine(roaming, @"Mozilla\Firefox\Profiles");
        if (Directory.Exists(firefox))
            foreach (var folder in Directory.EnumerateDirectories(firefox))
                if (File.Exists(Path.Combine(folder, "places.sqlite")))
                    Add("Mozilla Firefox", Path.GetFileName(folder) is var n && n.Contains('.') ? n[(n.IndexOf('.') + 1)..] : n, folder, true);
        return found;
    }

    private static Dictionary<string, string> ProfileNames(string root)
    {
        var names = new Dictionary<string, string>();
        try
        {
            using var state = JsonDocument.Parse(File.ReadAllText(Path.Combine(root, "Local State")));
            if (state.RootElement.TryGetProperty("profile", out var p) && p.TryGetProperty("info_cache", out var cache))
                foreach (var profile in cache.EnumerateObject())
                    if (profile.Value.TryGetProperty("name", out var name)) names[profile.Name] = name.GetString() ?? "";
        }
        catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException or InvalidOperationException) { } // назви — лише підказка
        return names;
    }

    // ---------- Закладки ----------

    public static List<ImportedNode> Bookmarks(ImportSource source)
    {
        if (source.IsFirefox) return WithCopy(source, "places.sqlite", FirefoxBookmarks) ?? [];
        var path = Path.Combine(source.Folder, "Bookmarks");
        if (!File.Exists(path)) return [];
        using var document = JsonDocument.Parse(ReadShared(path));
        if (!document.RootElement.TryGetProperty("roots", out var roots)) return [];
        var result = new List<ImportedNode>();
        foreach (var (key, title) in new[] { ("bookmark_bar", ""), ("other", "Інші закладки"), ("synced", "Закладки з телефона") })
        {
            if (!roots.TryGetProperty(key, out var root)) continue;
            var children = Nodes(root);
            if (title.Length == 0) result.AddRange(children);
            else if (children.Count > 0) result.Add(new ImportedNode(title, "", children));
        }
        return result;
    }

    private static List<ImportedNode> Nodes(JsonElement folder)
    {
        var result = new List<ImportedNode>();
        if (!folder.TryGetProperty("children", out var children)) return result;
        foreach (var child in children.EnumerateArray())
        {
            var title = child.TryGetProperty("name", out var n) ? n.GetString() ?? "" : "";
            if (child.TryGetProperty("url", out var url)) result.Add(new ImportedNode(title, url.GetString() ?? "", []));
            else if (Nodes(child) is { Count: > 0 } inner) result.Add(new ImportedNode(title, "", inner));
        }
        return result;
    }

    private static List<ImportedNode> FirefoxBookmarks(SqliteConnection db)
    {
        var rows = new List<(long Id, long Parent, bool Folder, string Title, string Url, string Guid)>();
        using (var command = db.CreateCommand())
        {
            command.CommandText = "SELECT b.id, b.parent, b.type, IFNULL(b.title,''), IFNULL(p.url,''), b.guid FROM moz_bookmarks b LEFT JOIN moz_places p ON p.id=b.fk WHERE b.type IN (1,2) ORDER BY b.parent, b.position";
            using var reader = command.ExecuteReader();
            while (reader.Read())
                rows.Add((reader.GetInt64(0), reader.GetInt64(1), reader.GetInt64(2) == 2, reader.GetString(3), reader.GetString(4), reader.GetString(5)));
        }
        var children = rows.Where(r => r.Id != r.Parent).ToLookup(r => r.Parent);
        List<ImportedNode> Collect(long parent, int depth) => depth > 50 ? [] : children[parent]
            .Select(r => new ImportedNode(r.Title, r.Url, r.Folder ? Collect(r.Id, depth + 1) : []))
            .Where(n => n.Url.Length > 0 || n.Children.Count > 0).ToList();

        var result = new List<ImportedNode>();
        foreach (var (guid, title) in new[] { ("toolbar_____", ""), ("menu________", "Меню закладок"), ("unfiled_____", "Інші закладки"), ("mobile______", "Закладки з телефона") })
        {
            if (rows.Find(r => r.Guid == guid) is not { Id: > 0 } root) continue;
            var inner = Collect(root.Id, 0);
            if (title.Length == 0) result.AddRange(inner);
            else if (inner.Count > 0) result.Add(new ImportedNode(title, "", inner));
        }
        return result;
    }

    // ---------- Історія ----------

    public static List<HistoryEntry> History(ImportSource source, int limit) => WithCopy(source, source.IsFirefox ? "places.sqlite" : "History", db =>
    {
        using var command = db.CreateCommand();
        command.CommandText = source.IsFirefox
            ? "SELECT p.url, IFNULL(p.title,''), v.visit_date FROM moz_historyvisits v JOIN moz_places p ON p.id=v.place_id WHERE v.visit_type NOT IN (4,7,8) ORDER BY v.visit_date DESC LIMIT $limit"
            : "SELECT u.url, IFNULL(u.title,''), v.visit_time FROM visits v JOIN urls u ON u.id=v.url WHERE u.hidden=0 ORDER BY v.visit_time DESC LIMIT $limit";
        command.Parameters.AddWithValue("$limit", limit);
        var start = source.IsFirefox ? DateTimeOffset.UnixEpoch : new DateTimeOffset(1601, 1, 1, 0, 0, 0, TimeSpan.Zero); // мікросекунди від цієї дати
        var result = new List<HistoryEntry>();
        using var reader = command.ExecuteReader();
        while (reader.Read())
        {
            var time = reader.GetInt64(2);
            if (time <= 0 || time > 20_000_000_000_000_000 || !AddressParser.IsWeb(reader.GetString(0))) continue;
            result.Add(new HistoryEntry { Url = reader.GetString(0), Title = reader.GetString(1), VisitedAt = start.AddTicks(time * 10).ToLocalTime() });
        }
        return result;
    }) ?? [];

    /// <summary>Відкритий браузер тримає базу зайнятою, тому працюємо з тимчасовою копією та одразу її видаляємо.</summary>
    private static T? WithCopy<T>(ImportSource source, string name, Func<SqliteConnection, T> read) where T : class
    {
        var path = Path.Combine(source.Folder, name);
        if (!File.Exists(path)) return null;
        var temp = Directory.CreateTempSubdirectory("obriy-import").FullName;
        try
        {
            foreach (var suffix in new[] { "", "-wal", "-journal" })
                if (File.Exists(path + suffix)) File.WriteAllBytes(Path.Combine(temp, "db" + suffix), ReadShared(path + suffix));
            using var db = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = Path.Combine(temp, "db"), Pooling = false }.ToString());
            db.Open();
            return read(db);
        }
        finally
        {
            try { Directory.Delete(temp, true); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        }
    }

    private static byte[] ReadShared(string path)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using var copy = new MemoryStream();
        stream.CopyTo(copy);
        return copy.ToArray();
    }
}
