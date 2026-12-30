using System.Net;
using System.Text.RegularExpressions;

namespace Obriy.Core;

/// <summary>Перетворює введене в адресний рядок на URL: адреса, внутрішня сторінка або пошук.</summary>
public static partial class AddressParser
{
    /// <summary>Віртуальний хост внутрішніх сторінок (зона .example зарезервована й не існує в DNS).</summary>
    public const string InternalHost = "obriy.example";

    public static readonly IReadOnlyList<string> Pages =
        ["newtab", "history", "bookmarks", "downloads", "settings", "reader"];

    [GeneratedRegex(@"^[^\s/:?#@]+\.([a-z]{2,63}|xn--[a-z0-9-]+|\p{L}{2,63})\.?(:\d{1,5})?([/?#].*)?$", RegexOptions.IgnoreCase)]
    private static partial Regex DomainPattern();

    [GeneratedRegex(@"^(localhost|\d{1,3}(\.\d{1,3}){3}|\[[0-9a-f:.]+\])(:\d{1,5})?([/?#].*)?$", RegexOptions.IgnoreCase)]
    private static partial Regex LocalPattern();

    [GeneratedRegex(@"^[a-z]:[\\/]", RegexOptions.IgnoreCase)]
    private static partial Regex DrivePathPattern();

    public static string InternalUrl(string page) => $"https://{InternalHost}/{page}.html";

    /// <summary>Назва внутрішньої сторінки або null, якщо URL веде на звичайний сайт.</summary>
    public static string? InternalPage(string? url)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri)
            || uri.Scheme != Uri.UriSchemeHttps
            || !uri.IsDefaultPort
            || !string.Equals(uri.Host, InternalHost, StringComparison.OrdinalIgnoreCase))
            return null;
        var name = uri.AbsolutePath.Trim('/');
        if (name.EndsWith(".html", StringComparison.Ordinal)) name = name[..^5];
        return Pages.Contains(name) ? name : null;
    }

    /// <summary>Чи можна відкрити URL без додаткової обробки (javascript:, data: тощо відсіюються).</summary>
    public static bool IsNavigable(string? url) =>
        Uri.TryCreate(url, UriKind.Absolute, out var uri)
        && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps || uri.Scheme == Uri.UriSchemeFile);

    public static bool IsWeb(string? url) =>
        Uri.TryCreate(url, UriKind.Absolute, out var uri)
        && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps)
        && !string.Equals(uri.Host, InternalHost, StringComparison.OrdinalIgnoreCase);

    public static string Resolve(string input, SearchEngine engine)
    {
        var text = input.Trim();
        if (text.Length == 0) return InternalUrl("newtab");

        if (text.StartsWith("obriy://", StringComparison.OrdinalIgnoreCase))
        {
            var page = text[8..].Trim('/').ToLowerInvariant();
            return InternalUrl(Pages.Contains(page) ? page : "newtab");
        }

        if (text.Equals("about:blank", StringComparison.OrdinalIgnoreCase)) return "about:blank";
        if (DrivePathPattern().IsMatch(text) && Uri.TryCreate(text, UriKind.Absolute, out var file)) return file.AbsoluteUri;
        if (text.Contains("://") && IsNavigable(text)) return text;

        if (LocalPattern().Match(text) is { Success: true } local)
        {
            var host = local.Groups[1].Value.Trim('[', ']');
            if (host.Equals("localhost", StringComparison.OrdinalIgnoreCase) || IPAddress.TryParse(host, out _))
                return "http://" + text;
        }

        if (DomainPattern().IsMatch(text) && Uri.TryCreate("https://" + text, UriKind.Absolute, out _))
            return "https://" + text;

        return SearchUrl(text, engine);
    }

    public static string SearchUrl(string query, SearchEngine engine)
    {
        var q = Uri.EscapeDataString(query);
        return engine switch
        {
            SearchEngine.DuckDuckGo => $"https://duckduckgo.com/?q={q}",
            SearchEngine.Bing => $"https://www.bing.com/search?q={q}",
            SearchEngine.Brave => $"https://search.brave.com/search?q={q}",
            _ => $"https://www.google.com/search?q={q}",
        };
    }

    /// <summary>Текст для адресного рядка: внутрішні сторінки показуються як obriy://…</summary>
    public static string ToDisplay(string? url)
    {
        if (string.IsNullOrEmpty(url) || url == "about:blank") return "";
        return InternalPage(url) switch
        {
            null => url,
            "newtab" => "",
            var page => "obriy://" + page,
        };
    }

    public static string HostOf(string url)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri)) return url;
        var host = uri.Host;
        return host.StartsWith("www.", StringComparison.OrdinalIgnoreCase) ? host[4..] : host;
    }
}
