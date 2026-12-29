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

public sealed class BookmarkStore(List<Bookmark> items)
{
    public List<Bookmark> Items { get; } = items;

    public bool Contains(string? url) => Items.Exists(b => b.Url == url);

    /// <summary>Додає або прибирає закладку. Повертає true, якщо після виклику вона існує.</summary>
    public bool Toggle(string url, string title, DateTimeOffset now)
    {
        if (Remove(url)) return false;
        Items.Add(new Bookmark { Url = url, Title = title.Length > 0 ? title : AddressParser.HostOf(url), AddedAt = now });
        return true;
    }

    public bool Remove(string url) => Items.RemoveAll(b => b.Url == url) > 0;
}

public static class Suggestions
{
    /// <summary>Підказки лише з локальних даних: спершу закладки, далі історія за частотою відвідувань.</summary>
    public static List<Suggestion> Find(string query, BookmarkStore bookmarks, HistoryStore history, int limit)
    {
        if (string.IsNullOrWhiteSpace(query)) return [];
        var marked = bookmarks.Items
            .Where(b => HistoryStore.Matches(b.Title, b.Url, query))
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
