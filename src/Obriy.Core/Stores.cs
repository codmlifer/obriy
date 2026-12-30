namespace Obriy.Core;

/// <summary>Історія переглядів: від найстаршого запису до найновішого.</summary>
public sealed class HistoryStore(List<HistoryEntry> entries, int capacity = 10_000)
{
    public List<HistoryEntry> Entries { get; } = entries;

    public void Visit(string url, string title, DateTimeOffset now)
    {
        if (!AddressParser.IsWeb(url)) return;
        if (Entries.Count > 0 && Entries[^1].Url == url)
        {
            Entries[^1].VisitedAt = now;
            if (title.Length > 0) Entries[^1].Title = title;
            return;
        }
        Entries.Add(new HistoryEntry { Url = url, Title = title, VisitedAt = now });
        if (Entries.Count > capacity) Entries.RemoveRange(0, Entries.Count - capacity);
    }

    /// <summary>Заголовок часто приходить уже після переходу — дописуємо його в останній запис цієї адреси.</summary>
    public bool SetTitle(string url, string title)
    {
        var entry = Entries.FindLast(e => e.Url == url);
        if (entry is null || title.Length == 0 || entry.Title == title) return false;
        entry.Title = title;
        return true;
    }

    public IEnumerable<HistoryEntry> Search(string query, int limit) =>
        Entries.AsEnumerable().Reverse().Where(e => Matches(e.Title, e.Url, query)).Take(limit);

    /// <summary>Додає записи з іншого браузера. Наявні лишаються; якщо місця бракує, відкидаємо найстаріші з перенесених.</summary>
    public int Import(List<HistoryEntry> imported)
    {
        var known = Entries.Select(e => (e.Url, e.VisitedAt.ToUnixTimeSeconds())).ToHashSet();
        var fresh = imported.Where(e => known.Add((e.Url, e.VisitedAt.ToUnixTimeSeconds())))
            .OrderByDescending(e => e.VisitedAt).Take(Math.Max(0, capacity - Entries.Count)).ToList();
        var all = Entries.Concat(fresh).OrderBy(e => e.VisitedAt).ToList();
        Entries.Clear();
        Entries.AddRange(all);
        return fresh.Count;
    }

    public bool Remove(Guid id) => Entries.RemoveAll(e => e.Id == id) > 0;

    public void Clear() => Entries.Clear();

    public List<SiteSummary> TopSites(int count) =>
        Entries.GroupBy(e => AddressParser.HostOf(e.Url), StringComparer.OrdinalIgnoreCase)
            .Select(g => new SiteSummary(g.Key, new Uri(g.Last().Url).GetLeftPart(UriPartial.Authority) + "/", g.Last().Title, g.Count()))
            .OrderByDescending(s => s.Visits)
            .Take(count)
            .ToList();

    internal static bool Matches(string title, string url, string query) =>
        query.Split(' ', StringSplitOptions.RemoveEmptyEntries).All(word =>
            title.Contains(word, StringComparison.OrdinalIgnoreCase) || url.Contains(word, StringComparison.OrdinalIgnoreCase));
}

/// <summary>Закладки й папки одним списком; вкладеність задає Parent.</summary>
public sealed class BookmarkStore
{
    public List<Bookmark> Items { get; }

    public BookmarkStore(List<Bookmark> items)
    {
        Items = items;
        // Пошкоджений файл не має ховати закладок: загублені та зациклені повертаємо на панель
        foreach (var item in items) if (item.Parent is not null && !ReachesRoot(item)) item.Parent = null;
    }

    private Bookmark? Folder(Guid? id) => id is null ? null : Items.Find(b => b.Id == id && b.IsFolder);

    private bool ReachesRoot(Bookmark item)
    {
        var seen = new HashSet<Guid> { item.Id };
        for (var parent = item.Parent; parent is not null; parent = Folder(parent)!.Parent)
            if (Folder(parent) is null || !seen.Add(parent.Value)) return false;
        return true;
    }

    public bool Contains(string? url) => Find(url) is not null;
    public Bookmark? Find(string? url) => string.IsNullOrEmpty(url) ? null : Items.Find(b => !b.IsFolder && b.Url == url);
    public IEnumerable<Bookmark> Children(Guid? parent) => Items.Where(b => b.Parent == parent);

    /// <summary>Усі папки деревом: батьківська перед вкладеними, з глибиною вкладеності.</summary>
    public IEnumerable<(Bookmark Folder, int Depth)> Folders(Guid? parent = null, int depth = 0)
    {
        foreach (var folder in Children(parent).Where(b => b.IsFolder))
        {
            yield return (folder, depth);
            foreach (var inner in Folders(folder.Id, depth + 1)) yield return inner;
        }
    }

    public Bookmark Add(string url, string title, DateTimeOffset now, Guid? parent = null)
    {
        var item = new Bookmark { Url = url, Title = title.Length > 0 ? title : AddressParser.HostOf(url), AddedAt = now, Parent = Folder(parent)?.Id };
        Items.Add(item);
        return item;
    }

    public Bookmark AddFolder(string title, DateTimeOffset now, Guid? parent = null)
    {
        var folder = new Bookmark { IsFolder = true, Title = title.Trim().Length > 0 ? title.Trim() : "Нова папка", AddedAt = now, Parent = Folder(parent)?.Id };
        Items.Add(folder);
        return folder;
    }

    /// <summary>Додає або прибирає закладку. Повертає true, якщо після виклику вона існує.</summary>
    public bool Toggle(string url, string title, DateTimeOffset now)
    {
        if (Remove(url)) return false;
        Add(url, title, now);
        return true;
    }

    public bool Remove(string url) => Items.RemoveAll(b => !b.IsFolder && b.Url == url) > 0;

    /// <summary>Видаляє закладку або папку з усім вмістом.</summary>
    public bool Delete(Guid id)
    {
        if (!Items.Exists(b => b.Id == id)) return false;
        foreach (var child in Children(id).ToList()) Delete(child.Id);
        return Items.RemoveAll(b => b.Id == id) > 0;
    }

    public bool Rename(Guid id, string title)
    {
        if (Items.Find(b => b.Id == id) is not { } item || title.Trim().Length == 0) return false;
        item.Title = title.Trim();
        return true;
    }

    /// <summary>Переносить у папку перед указаним елементом або в кінець. Папку не можна покласти в саму себе.</summary>
    public bool Move(Guid id, Guid? parent, Guid? before = null)
    {
        if (Items.Find(b => b.Id == id) is not { } item || id == before || (parent is not null && Folder(parent) is null)) return false;
        for (var p = parent; p is not null; p = Folder(p)?.Parent) if (p == id) return false;
        item.Parent = parent;
        Items.Remove(item);
        var index = before is null ? -1 : Items.FindIndex(b => b.Id == before && b.Parent == parent);
        Items.Insert(index < 0 ? Items.Count : index, item);
        return true;
    }

    /// <summary>Переносить закладки з іншого браузера в папку з його назвою. Уже наявні адреси пропускає.</summary>
    public int Import(string folderName, List<ImportedNode> nodes, DateTimeOffset now)
    {
        var known = Items.Where(b => !b.IsFolder).Select(b => b.Url).ToHashSet();
        var count = 0;
        void AddAll(List<ImportedNode> list, Func<Guid> parent)
        {
            foreach (var node in list)
            {
                if (node.Url.Length > 0)
                {
                    if (!AddressParser.IsWeb(node.Url) || !known.Add(node.Url)) continue;
                    Add(node.Url, node.Title, now, parent());
                    count++;
                }
                else AddAll(node.Children, Lazy(node.Title, () => parent()));
            }
        }
        // Папку створюємо, лише коли в неї є що покласти; повторний імпорт доповнює ту саму
        Func<Guid> Lazy(string title, Func<Guid?> parent)
        {
            Guid? id = null;
            return () =>
            {
                if (id is not null) return id.Value;
                var place = parent();
                return (id = (Children(place).FirstOrDefault(b => b.IsFolder && b.Title == title.Trim()) ?? AddFolder(title, now, place)).Id).Value;
            };
        }
        AddAll(nodes, Lazy(folderName, () => null));
        return count;
    }
}

public static class Suggestions
{
    /// <summary>Підказки лише з локальних даних: спершу закладки, далі історія за частотою відвідувань.</summary>
    public static List<Suggestion> Find(string query, BookmarkStore bookmarks, HistoryStore history, int limit)
    {
        if (string.IsNullOrWhiteSpace(query)) return [];
        var marked = bookmarks.Items
            .Where(b => !b.IsFolder && HistoryStore.Matches(b.Title, b.Url, query))
            .Select(b => new Suggestion(b.Title, b.Url, true));
        var visited = history.Entries
            .Where(e => HistoryStore.Matches(e.Title, e.Url, query))
            .GroupBy(e => e.Url)
            .OrderByDescending(g => AddressParser.HostOf(g.Key).StartsWith(query, StringComparison.OrdinalIgnoreCase))
            .ThenByDescending(g => g.Count())
            .Select(g => new Suggestion(g.Last().Title, g.Key, false));
        return marked.Concat(visited).DistinctBy(s => s.Url).Take(limit).ToList();
    }
}
