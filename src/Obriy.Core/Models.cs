namespace Obriy.Core;

public enum SearchEngine { Google, DuckDuckGo, Bing, Brave }
public enum ThemeChoice { System, Light, Dark }
public enum TrackingLevel { None, Basic, Balanced, Strict }

public sealed class BrowserSettings
{
    public SearchEngine SearchEngine { get; set; } = SearchEngine.Google;
    public ThemeChoice Theme { get; set; } = ThemeChoice.System;
    public Place Style { get; set; } = Place.Steppe;
    /// <summary>Чи рухається краєвид на новій вкладці.</summary>
    public bool AnimateScene { get; set; } = true;
    public TrackingLevel Tracking { get; set; } = TrackingLevel.Balanced;
    /// <summary>Порожньо — сторінка нової вкладки.</summary>
    public string HomePage { get; set; } = "";
    public bool RestoreSession { get; set; } = true;
    public bool ShowBookmarksBar { get; set; } = true;
    public bool SavePasswords { get; set; } = true;
    public bool BlockAds { get; set; } = true;
    /// <summary>Сайти, на яких користувач вимкнув блокування реклами.</summary>
    public List<string> AdsAllowedOn { get; set; } = [];
    /// <summary>Завантажувати нові версії самостійно й встановлювати їх під час закриття браузера.</summary>
    public bool AutoUpdate { get; set; } = true;
    /// <summary>Де стоять інструменти розробника: bottom або right.</summary>
    public string ToolsDock { get; set; } = "bottom";
    public double ToolsHeight { get; set; } = 340;
    public double ToolsWidth { get; set; } = 520;
    public double WindowWidth { get; set; } = 1280;
    public double WindowHeight { get; set; } = 820;
    public bool WindowMaximized { get; set; }

    /// <summary>Змінює налаштування зі сторінки settings. Повертає false для невідомого ключа чи значення.</summary>
    public bool TrySet(string key, string value)
    {
        switch (key)
        {
            case "searchEngine" when TryEnum<SearchEngine>(value, out var engine): SearchEngine = engine; return true;
            case "theme" when TryEnum<ThemeChoice>(value, out var theme): Theme = theme; return true;
            case "style" when TryEnum<Place>(value, out var place): Style = place; return true;
            case "animateScene" when bool.TryParse(value, out var b): AnimateScene = b; return true;
            case "tracking" when TryEnum<TrackingLevel>(value, out var level): Tracking = level; return true;
            case "homePage": HomePage = value.Trim(); return true;
            case "restoreSession" when bool.TryParse(value, out var b): RestoreSession = b; return true;
            case "showBookmarksBar" when bool.TryParse(value, out var b): ShowBookmarksBar = b; return true;
            case "savePasswords" when bool.TryParse(value, out var b): SavePasswords = b; return true;
            case "autoUpdate" when bool.TryParse(value, out var b): AutoUpdate = b; return true;
            case "blockAds" when bool.TryParse(value, out var b): BlockAds = b; return true;
            default: return false;
        }
    }

    private static bool TryEnum<T>(string value, out T result) where T : struct, Enum =>
        Enum.TryParse(value, out result) && Enum.IsDefined(result);
}

public sealed class HistoryEntry
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Url { get; set; } = "";
    public string Title { get; set; } = "";
    public DateTimeOffset VisitedAt { get; set; }
}

/// <summary>Закладка або папка. Порядок у списку — це й порядок показу.</summary>
public sealed class Bookmark
{
    public Guid Id { get; set; } = Guid.NewGuid();
    /// <summary>Папка, у якій лежить; null — панель закладок.</summary>
    public Guid? Parent { get; set; }
    public bool IsFolder { get; set; }
    public string Url { get; set; } = "";
    public string Title { get; set; } = "";
    public DateTimeOffset AddedAt { get; set; }
}

public sealed class DownloadRecord
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Url { get; set; } = "";
    public string FilePath { get; set; } = "";
    public long Received { get; set; }
    public long? Total { get; set; }
    /// <summary>active, done або failed.</summary>
    public string State { get; set; } = "active";
    public DateTimeOffset StartedAt { get; set; }
}

public sealed class SessionTab
{
    public string Url { get; set; } = "";
    public string Title { get; set; } = "";
    /// <summary>Номер вкладки, показаної поруч із цією.</summary>
    public int? Beside { get; set; }
}

public sealed class SessionWindow
{
    public List<SessionTab> Tabs { get; set; } = [];
    public int Active { get; set; }
}

public sealed record SiteSummary(string Host, string Url, string Title, int Visits);
public sealed record Suggestion(string Title, string Url, bool IsBookmark);
