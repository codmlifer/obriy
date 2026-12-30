using System.Windows.Threading;
using Microsoft.Web.WebView2.Core;
using Obriy.Core;

namespace Obriy;

/// <summary>Спільні для всіх вікон дані: налаштування, історія, закладки, завантаження, сеанс.</summary>
public sealed class BrowserServices
{
    private readonly DispatcherTimer _saveTimer;
    private readonly HashSet<string> _dirty = [];
    private Task<CoreWebView2Environment>? _environment;

    public string DataDir { get; }
    public BrowserSettings Settings { get; }
    public HistoryStore History { get; }
    public BookmarkStore Bookmarks { get; }
    public List<DownloadRecord> Downloads { get; }

    /// <summary>Папка, у яку додавали закладку востаннє.</summary>
    public Guid? LastBookmarkFolder { get; set; }

    public event Action? SettingsChanged;
    public event Action? BookmarksChanged;

    public BrowserServices(string dataDir)
    {
        DataDir = dataDir;
        Directory.CreateDirectory(dataDir);
        Settings = JsonFile.Load<BrowserSettings>(PathOf("settings"));
        History = new HistoryStore(JsonFile.Load<List<HistoryEntry>>(PathOf("history")));
        Bookmarks = new BookmarkStore(JsonFile.Load<List<Bookmark>>(PathOf("bookmarks")));
        Downloads = JsonFile.Load<List<DownloadRecord>>(PathOf("downloads"));
        // Те, що не завершилося до закриття браузера, вже не продовжиться.
        foreach (var d in Downloads.Where(d => d.State == "active")) d.State = "failed";

        _saveTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
        _saveTimer.Tick += (_, _) => Flush();
    }

    private string PathOf(string name) => Path.Combine(DataDir, name + ".json");

    public Task<CoreWebView2Environment> GetEnvironmentAsync() =>
        _environment ??= CoreWebView2Environment.CreateAsync(null, Path.Combine(DataDir, "engine"),
            new CoreWebView2EnvironmentOptions { Language = "uk" });

    public void ResetEnvironment() => _environment = null;

    public void MarkDirty(string name)
    {
        _dirty.Add(name);
        if (!_saveTimer.IsEnabled) _saveTimer.Start();
    }

    public void NotifySettings() { MarkDirty("settings"); SettingsChanged?.Invoke(); }
    public void NotifyBookmarks() { MarkDirty("bookmarks"); BookmarksChanged?.Invoke(); }

    public void Flush()
    {
        _saveTimer.Stop();
        foreach (var name in _dirty.ToArray())
        {
            try
            {
                switch (name)
                {
                    case "settings": JsonFile.Save(PathOf(name), Settings); break;
                    case "history": JsonFile.Save(PathOf(name), History.Entries); break;
                    case "bookmarks": JsonFile.Save(PathOf(name), Bookmarks.Items); break;
                    case "downloads": JsonFile.Save(PathOf(name), Downloads); break;
                }
                _dirty.Remove(name);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                Log(e); // залишаємо позначку — спробуємо під час наступного збереження
            }
        }
    }

    public List<SessionWindow> LoadSession() => JsonFile.Load<List<SessionWindow>>(PathOf("session"));

    public void SaveSession(IEnumerable<SessionWindow> windows)
    {
        try { JsonFile.Save(PathOf("session"), windows.Where(w => w.Tabs.Count > 0).ToList()); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Log(e); }
    }

    public void Log(Exception e)
    {
        try { File.AppendAllText(Path.Combine(DataDir, "errors.log"), $"{DateTimeOffset.Now:u} {e}\n\n"); }
        catch (IOException) { }
    }
}
