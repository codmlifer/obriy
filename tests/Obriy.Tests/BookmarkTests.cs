using Microsoft.Data.Sqlite;
using Obriy.Core;

namespace Obriy.Tests;

public class BookmarkTests
{
    private static readonly DateTimeOffset Now = new(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Folders_nest_move_and_delete()
    {
        var b = new BookmarkStore([]);
        var work = b.AddFolder("Робота", Now);
        var inner = b.AddFolder("Проєкт", Now, work.Id);
        var a = b.Add("https://a.com/", "A", Now, inner.Id);
        var c = b.Add("https://c.com/", "C", Now);
        Assert.Equal([("Робота", 0), ("Проєкт", 1)], b.Folders().Select(f => (f.Folder.Title, f.Depth)));

        Assert.False(b.Move(work.Id, inner.Id)); // у власну вкладену
        Assert.False(b.Move(work.Id, work.Id));
        Assert.True(b.Move(c.Id, inner.Id, a.Id));
        Assert.Equal(["C", "A"], b.Children(inner.Id).Select(x => x.Title));

        Assert.True(b.Rename(work.Id, " Справи "));
        Assert.False(b.Rename(work.Id, " "));
        Assert.True(b.Delete(work.Id));
        Assert.Empty(b.Items);
    }

    [Fact]
    public void Lost_and_looped_items_return_to_the_bar()
    {
        var x = new Bookmark { IsFolder = true, Title = "X" };
        var y = new Bookmark { IsFolder = true, Title = "Y", Parent = x.Id };
        x.Parent = y.Id;
        var lost = new Bookmark { Url = "https://a.com/", Parent = Guid.NewGuid() };
        var b = new BookmarkStore([x, y, lost]);
        Assert.Null(lost.Parent);
        Assert.Equal(2, b.Folders().Count());
    }

    [Fact]
    public void Suggestions_skip_folders()
    {
        var b = new BookmarkStore([]);
        b.AddFolder("news", Now);
        Assert.Empty(Suggestions.Find("news", b, new HistoryStore([]), 5));
    }

    [Fact]
    public void Imports_chromium_profile_twice_without_duplicates()
    {
        var root = Directory.CreateTempSubdirectory("obriy-test").FullName;
        try
        {
            var user = Path.Combine(root, @"Google\Chrome\User Data");
            var profile = Directory.CreateDirectory(Path.Combine(user, "Profile 1")).FullName;
            File.WriteAllText(Path.Combine(user, "Local State"), """{"profile":{"info_cache":{"Profile 1":{"name":"Олена"}}}}""");
            File.WriteAllText(Path.Combine(profile, "Bookmarks"), """
                {"roots":{"bookmark_bar":{"children":[{"type":"url","name":"A","url":"https://a.com/"},
                  {"type":"folder","name":"Рецепти","children":[{"type":"url","name":"B","url":"https://b.com/"},{"type":"url","name":"js","url":"javascript:alert(1)"}]},
                  {"type":"folder","name":"Порожня","children":[]}]},
                 "other":{"children":[{"type":"url","name":"C","url":"https://c.com/"}]}}}
                """);
            Database(Path.Combine(profile, "History"), """
                CREATE TABLE urls(id INTEGER PRIMARY KEY, url TEXT, title TEXT, hidden INTEGER);
                CREATE TABLE visits(id INTEGER PRIMARY KEY, url INTEGER, visit_time INTEGER);
                INSERT INTO urls VALUES(1,'https://a.com/','A',0),(2,'chrome://settings/','S',0),(3,'https://h.com/','H',1);
                INSERT INTO visits VALUES(1,1,13411742400000000),(2,2,13411742400000000),(3,3,13411742400000000);
                """);

            var source = Assert.Single(BrowserImport.Find(root, root));
            Assert.Equal(("Google Chrome", "Олена"), (source.Browser, source.Profile));
            var b = new BookmarkStore([]);
            Assert.Equal(3, b.Import("Google Chrome", BrowserImport.Bookmarks(source), Now));
            Assert.Equal([("Google Chrome", 0), ("Рецепти", 1), ("Інші закладки", 1)], b.Folders().Select(f => (f.Folder.Title, f.Depth)));
            Assert.Equal(0, b.Import("Google Chrome", BrowserImport.Bookmarks(source), Now));
            Assert.Equal(3, b.Folders().Count());

            var h = new HistoryStore([]);
            var visits = BrowserImport.History(source, 100);
            Assert.Equal(1, h.Import(visits));
            Assert.Equal(0, h.Import(visits));
            Assert.Equal(new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero), h.Entries[0].VisitedAt);
        }
        finally { Directory.Delete(root, true); }
    }

    [Fact]
    public void Imports_open_firefox_database()
    {
        var root = Directory.CreateTempSubdirectory("obriy-test").FullName;
        try
        {
            var path = Path.Combine(Directory.CreateDirectory(Path.Combine(root, @"Mozilla\Firefox\Profiles\ab12.default")).FullName, "places.sqlite");
            // З'єднання лишається відкритим, як у запущеного Firefox: свіжі дані ще у файлі -wal
            using var open = new SqliteConnection($"Data Source={path};Pooling=False");
            open.Open();
            Run(open, """
                PRAGMA journal_mode=WAL;
                CREATE TABLE moz_places(id INTEGER PRIMARY KEY, url TEXT, title TEXT);
                CREATE TABLE moz_bookmarks(id INTEGER PRIMARY KEY, type INTEGER, fk INTEGER, parent INTEGER, position INTEGER, title TEXT, guid TEXT);
                CREATE TABLE moz_historyvisits(id INTEGER PRIMARY KEY, place_id INTEGER, visit_date INTEGER, visit_type INTEGER);
                INSERT INTO moz_places VALUES(1,'https://a.com/','A'),(2,'https://b.com/','B');
                INSERT INTO moz_bookmarks VALUES(1,2,NULL,0,0,'','root________'),(2,2,NULL,1,0,'menu','menu________'),(3,2,NULL,1,1,'toolbar','toolbar_____'),
                  (4,1,1,3,1,'A','a'),(5,2,NULL,3,0,'Папка','f'),(6,1,2,5,0,'B','b');
                INSERT INTO moz_historyvisits VALUES(1,1,1767225600000000,1),(2,2,1767225600000000,4);
                """);
            var source = Assert.Single(BrowserImport.Find(root, root));
            Assert.Equal("default", source.Profile);
            var nodes = BrowserImport.Bookmarks(source);
            Assert.Equal(["Папка", "A"], nodes.Select(n => n.Title));
            Assert.Equal("https://b.com/", nodes[0].Children[0].Url);
            Assert.Equal("https://a.com/", Assert.Single(BrowserImport.History(source, 10)).Url);
        }
        finally { Directory.Delete(root, true); }
    }

    private static void Database(string path, string sql)
    {
        using var db = new SqliteConnection($"Data Source={path};Pooling=False");
        db.Open();
        Run(db, sql);
    }

    private static void Run(SqliteConnection db, string sql)
    {
        using var command = db.CreateCommand();
        command.CommandText = sql;
        command.ExecuteNonQuery();
    }
}
