using Obriy.Core;

namespace Obriy.Tests;

public class StoreTests
{
    private static readonly DateTimeOffset Now = new(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void History_merges_reloads_and_skips_internal_pages()
    {
        var h = new HistoryStore([]);
        h.Visit("https://a.com/", "A", Now);
        h.Visit("https://a.com/", "", Now.AddMinutes(1));
        h.Visit(AddressParser.InternalUrl("settings"), "x", Now);
        var entry = Assert.Single(h.Entries);
        Assert.Equal("A", entry.Title);
        Assert.Equal(Now.AddMinutes(1), entry.VisitedAt);
    }

    [Fact]
    public void History_is_capped()
    {
        var h = new HistoryStore([], capacity: 3);
        for (var i = 0; i < 5; i++) h.Visit($"https://a.com/{i}", "", Now);
        Assert.Equal(["https://a.com/2", "https://a.com/3", "https://a.com/4"], h.Entries.Select(e => e.Url));
    }

    [Fact]
    public void Top_sites_group_by_host()
    {
        var h = new HistoryStore([]);
        h.Visit("https://b.com/", "B", Now);
        h.Visit("https://www.a.com/1", "A1", Now);
        h.Visit("https://a.com/2", "A2", Now);
        var top = h.TopSites(1);
        Assert.Equal(new SiteSummary("a.com", "https://a.com/", "A2", 2), Assert.Single(top));
    }

    [Fact]
    public void Suggestions_prefer_bookmarks_and_do_not_repeat()
    {
        var h = new HistoryStore([]);
        h.Visit("https://news.com/", "Новини", Now);
        h.Visit("https://other.com/news", "Other", Now);
        var b = new BookmarkStore([]);
        Assert.True(b.Toggle("https://other.com/news", "Other", Now));
        var found = Suggestions.Find("news", b, h, 5);
        Assert.Equal(["https://other.com/news", "https://news.com/"], found.Select(s => s.Url));
        Assert.True(found[0].IsBookmark);
    }

    [Fact]
    public void Bookmark_toggle_removes()
    {
        var b = new BookmarkStore([]);
        b.Toggle("https://a.com/", "", Now);
        Assert.Equal("a.com", b.Items[0].Title);
        Assert.False(b.Toggle("https://a.com/", "", Now));
        Assert.Empty(b.Items);
    }

    [Fact]
    public void Settings_reject_bad_values()
    {
        var s = new BrowserSettings();
        Assert.True(s.TrySet("searchEngine", "Brave"));
        Assert.False(s.TrySet("searchEngine", "99"));
        Assert.False(s.TrySet("windowWidth", "1"));
        Assert.Equal(SearchEngine.Brave, s.SearchEngine);
    }

    [Fact]
    public void Json_round_trips_and_sets_broken_file_aside()
    {
        var dir = Directory.CreateTempSubdirectory("obriy-test").FullName;
        try
        {
            var path = Path.Combine(dir, "settings.json");
            JsonFile.Save(path, new BrowserSettings { Theme = ThemeChoice.Dark });
            Assert.Equal(ThemeChoice.Dark, JsonFile.Load<BrowserSettings>(path).Theme);
            File.WriteAllText(path, "{oops");
            Assert.Equal(ThemeChoice.System, JsonFile.Load<BrowserSettings>(path).Theme);
            Assert.True(File.Exists(path + ".bad"));
        }
        finally { Directory.Delete(dir, true); }
    }
}
