namespace Obriy.Core;

[Flags]
public enum RequestKind
{
    Other = 1, Script = 2, Image = 4, Stylesheet = 8, Xhr = 16, Subdocument = 32, Media = 64, Font = 128, Ping = 256, WebSocket = 512,
    Popup = 1024,
    /// <summary>Лише для винятків: дозволити сторінку повністю, без приховування або без загальних правил приховування.</summary>
    Document = 2048, ElemHide = 4096, GenericHide = 8192,
    Usual = Other | Script | Image | Stylesheet | Xhr | Subdocument | Media | Font | Ping | WebSocket,
}

/// <summary>
/// Фільтри реклами у форматі Adblock Plus (EasyList, AdGuard): мережеві правила й приховування елементів.
/// Правила, яких рушій не може виконати точно (регулярні вирази, скриптлети, заміна вмісту), пропускаємо.
/// </summary>
public sealed class AdFilter
{
    private sealed class Rule
    {
        public required string[] Parts;
        public bool HostAnchor, StartAnchor, EndAnchor, Exception, Important;
        public bool? ThirdParty;
        public RequestKind Kinds;
        public string[] On = [], NotOn = [];
    }

    private readonly Dictionary<string, List<Rule>> _byHost = new(StringComparer.Ordinal);
    private readonly Dictionary<string, List<Rule>> _byToken = new(StringComparer.Ordinal);
    private readonly List<Rule> _rest = [];

    private readonly List<string> _generic = [];
    private readonly Dictionary<string, List<string>> _genericByToken = new(StringComparer.Ordinal);
    private readonly Dictionary<string, List<string>> _hideOn = new(StringComparer.Ordinal);
    private readonly Dictionary<string, List<string>> _showOn = new(StringComparer.Ordinal);
    private readonly HashSet<string> _neverHide = new(StringComparer.Ordinal);

    public int RuleCount { get; private set; }

    public static AdFilter Parse(IEnumerable<string> lines)
    {
        var filter = new AdFilter();
        foreach (var line in lines) filter.Add(line.Trim());
        return filter;
    }

    // ---------- Розбір ----------

    private void Add(string line)
    {
        if (line.Length < 3 || line[0] is '!' or '[') return;
        var hash = line.IndexOf('#');
        while (hash >= 0 && hash + 1 < line.Length)
        {
            if (line[hash + 1] == '#') { AddHide(line[..hash], line[(hash + 2)..], false); return; }
            if (line.AsSpan(hash).StartsWith("#@#")) { AddHide(line[..hash], line[(hash + 3)..], true); return; }
            // Розширені правила (#?#, #$#, #%#, #@$# тощо) потребують виконання сторонніх скриптів
            if (line[hash + 1] is '?' or '$' or '%' or '@' && line.IndexOf('#', hash + 1) is var next && next > 0 && next - hash <= 4) return;
            hash = line.IndexOf('#', hash + 1);
        }
        AddNetwork(line);
    }

    private void AddNetwork(string text)
    {
        var rule = new Rule { Parts = [], Kinds = RequestKind.Usual };
        if (text.StartsWith("@@")) { rule.Exception = true; text = text[2..]; }
        var dollar = text.LastIndexOf('$');
        if (text.StartsWith('/') && (text.EndsWith('/') || text.Contains("/$")) && text.Length > 1 && text.IndexOfAny(['\\', '(', '[', '{']) >= 0) return;
        if (dollar >= 0 && dollar < text.Length - 1 && !text[(dollar + 1)..].Contains('/'))
        {
            if (!Options(rule, text[(dollar + 1)..])) return;
            text = text[..dollar];
        }
        text = text.ToLowerInvariant();
        if (text.StartsWith("||")) { rule.HostAnchor = true; text = text[2..]; }
        else if (text.StartsWith('|')) { rule.StartAnchor = true; text = text[1..]; }
        if (text.EndsWith('|')) { rule.EndAnchor = true; text = text[..^1]; }
        if (text.StartsWith('*')) rule.HostAnchor = rule.StartAnchor = false;
        if (text.EndsWith('*')) rule.EndAnchor = false;
        rule.Parts = text.Split('*', StringSplitOptions.RemoveEmptyEntries);
        // Надто загальне правило без жодного обмеження заблокувало б усе
        if (rule.Parts.Length == 0 && rule.On.Length == 0) return;
        RuleCount++;

        if (rule is { HostAnchor: true, Parts.Length: > 0 })
        {
            var end = rule.Parts[0].IndexOfAny(['^', '/', ':', '?']);
            if (end > 0) { Put(_byHost, rule.Parts[0][..end], rule); return; }
            if (end < 0 && rule is { Parts.Length: 1, EndAnchor: true }) { Put(_byHost, rule.Parts[0], rule); return; }
        }
        if (BestToken(rule) is { } token) Put(_byToken, token, rule);
        else _rest.Add(rule);
    }

    private static bool Options(Rule rule, string text)
    {
        RequestKind only = 0, except = 0;
        foreach (var raw in text.Split(',', StringSplitOptions.TrimEntries))
        {
            var no = raw.StartsWith('~');
            var name = no ? raw[1..] : raw;
            var kind = name switch
            {
                "script" => RequestKind.Script, "image" => RequestKind.Image, "stylesheet" or "css" => RequestKind.Stylesheet,
                "xmlhttprequest" or "xhr" => RequestKind.Xhr, "subdocument" or "frame" => RequestKind.Subdocument, "media" => RequestKind.Media,
                "font" => RequestKind.Font, "ping" or "beacon" => RequestKind.Ping, "websocket" => RequestKind.WebSocket,
                "other" or "object" or "object-subrequest" => RequestKind.Other, "popup" => RequestKind.Popup,
                "document" or "doc" => RequestKind.Document, "elemhide" or "ehide" => RequestKind.ElemHide, "generichide" or "ghide" => RequestKind.GenericHide,
                "all" => RequestKind.Usual | RequestKind.Popup,
                _ => (RequestKind)0,
            };
            if (kind != 0) { if (no) except |= kind; else only |= kind; continue; }
            switch (name)
            {
                case "third-party" or "3p": rule.ThirdParty = !no; break;
                case "first-party" or "1p": rule.ThirdParty = no; break;
                case "important": rule.Important = true; break;
                case "match-case" or "_" or "": break;
                case var d when d.StartsWith("domain=") || d.StartsWith("from="):
                    var domains = d[(d.IndexOf('=') + 1)..].ToLowerInvariant().Split('|');
                    if (domains.Any(x => x.StartsWith('/'))) return false;
                    rule.On = domains.Where(x => !x.StartsWith('~')).ToArray();
                    rule.NotOn = domains.Where(x => x.StartsWith('~')).Select(x => x[1..]).ToArray();
                    break;
                default: return false;
            }
        }
        if (only != 0) rule.Kinds = only;
        rule.Kinds &= ~except;
        if (!rule.Exception) rule.Kinds &= ~(RequestKind.Document | RequestKind.ElemHide | RequestKind.GenericHide);
        return rule.Kinds != 0;
    }

    private static bool IsTokenChar(char c) => char.IsAsciiLetterOrDigit(c) || c == '%';

    /// <summary>Найдовше слово правила, яке в адресі напевно стоятиме окремо: за ним шукаємо, не перебираючи всі правила.</summary>
    private static string? BestToken(Rule rule)
    {
        string? best = null;
        for (var p = 0; p < rule.Parts.Length; p++)
        {
            var part = rule.Parts[p];
            for (var i = 0; i < part.Length;)
            {
                if (!IsTokenChar(part[i])) { i++; continue; }
                var start = i;
                while (i < part.Length && IsTokenChar(part[i])) i++;
                var left = start > 0 || (p == 0 && (rule.HostAnchor || rule.StartAnchor));
                var right = i < part.Length || (p == rule.Parts.Length - 1 && rule.EndAnchor);
                var token = part[start..i];
                if (left && right && token.Length > 1 && token is not ("http" or "https" or "www" or "com") && token.Length > (best?.Length ?? 0)) best = token;
            }
        }
        return best;
    }

    private void AddHide(string domains, string selector, bool exception)
    {
        if (selector.Length == 0 || selector.StartsWith("+js") || selector.StartsWith('^') || selector.StartsWith("script:")
            || selector.Contains(":-abp-") || selector.Contains(":has-text(") || selector.Contains(":matches-") || selector.Contains(":upward(")
            || selector.Contains(":style(") || selector.Contains(":remove(") || selector.Contains(":xpath(") || selector.Contains(":contains(")
            || selector.Contains(":min-text-length(") || selector.Contains(":others(") || selector.Contains(":watch-attr(") || selector.IndexOfAny(['{', '}']) >= 0) return;
        RuleCount++;
        var list = domains.ToLowerInvariant().Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (exception)
        {
            if (list.Length == 0) _neverHide.Add(selector);
            foreach (var d in list) Put(_showOn, d, selector);
            return;
        }
        var on = list.Where(d => !d.StartsWith('~')).ToArray();
        foreach (var d in list.Where(d => d.StartsWith('~'))) Put(_showOn, d[1..], selector);
        foreach (var d in on) Put(_hideOn, d, selector);
        if (on.Length > 0) return;
        if (LeadingName(selector) is { } name) Put(_genericByToken, name, selector);
        else _generic.Add(selector);
    }

    /// <summary>«.banner > a» → «.banner»: таке правило потрібне лише сторінкам, де є цей клас або ідентифікатор.</summary>
    private static string? LeadingName(string selector)
    {
        if (selector[0] is not ('.' or '#') || selector.Contains(',')) return null;
        var end = 1;
        while (end < selector.Length && (char.IsLetterOrDigit(selector[end]) || selector[end] is '-' or '_')) end++;
        return end > 1 && (end == selector.Length || selector[end] != '\\') ? selector[..end] : null;
    }

    private static void Put<T>(Dictionary<string, List<T>> map, string key, T value)
    {
        if (!map.TryGetValue(key, out var list)) map[key] = list = [];
        list.Add(value);
    }

    // ---------- Перевірка запитів ----------

    /// <summary>Чи блокувати запит, який робить сторінка pageHost.</summary>
    public bool Blocks(string url, string pageHost, RequestKind kind)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || uri.Scheme is not ("http" or "https" or "ws" or "wss")) return false;
        var context = new Context(uri.AbsoluteUri.ToLowerInvariant(), uri.IdnHost.ToLowerInvariant(), pageHost.ToLowerInvariant(), kind);
        return Find(context, exceptions: false) is { } rule && (rule.Important || Find(context, exceptions: true) is null);
    }

    /// <summary>Чи звільнено всю сторінку від блокування (Document) або від приховування елементів.</summary>
    public bool Exempts(string pageUrl, RequestKind kind) =>
        Uri.TryCreate(pageUrl, UriKind.Absolute, out var uri)
        && Find(new Context(uri.AbsoluteUri.ToLowerInvariant(), uri.IdnHost.ToLowerInvariant(), uri.IdnHost.ToLowerInvariant(), kind), exceptions: true) is not null;

    private readonly record struct Context(string Url, string Host, string Page, RequestKind Kind)
    {
        public int HostStart { get; } = Url.IndexOf("://", StringComparison.Ordinal) + 3;
        public bool ThirdParty { get; } = Page.Length > 0 && Domains.Site(Host) != Domains.Site(Page);
    }

    private Rule? Find(Context c, bool exceptions)
    {
        Rule? found = null;
        bool Check(List<Rule> rules)
        {
            foreach (var rule in rules)
            {
                if (rule.Exception != exceptions || !Applies(rule, c)) continue;
                found = rule;
                if (exceptions || rule.Important) return true;
            }
            return false;
        }

        foreach (var suffix in Domains.Suffixes(c.Host))
            if (_byHost.TryGetValue(suffix, out var rules) && Check(rules)) return found;
        var url = c.Url;
        for (var i = 0; i < url.Length;)
        {
            if (!IsTokenChar(url[i])) { i++; continue; }
            var start = i;
            while (i < url.Length && IsTokenChar(url[i])) i++;
            if (i - start > 1 && _byToken.GetAlternateLookup<ReadOnlySpan<char>>().TryGetValue(url.AsSpan(start, i - start), out var rules) && Check(rules)) return found;
        }
        Check(_rest);
        return found;
    }

    private static bool Applies(Rule rule, Context c)
    {
        if ((rule.Kinds & c.Kind) == 0) return false;
        if (rule.ThirdParty is { } third && third != c.ThirdParty) return false;
        if (rule.On.Length > 0 && !rule.On.Any(d => Domains.Covers(d, c.Page))) return false;
        if (rule.NotOn.Length > 0 && rule.NotOn.Any(d => Domains.Covers(d, c.Page))) return false;
        return Matches(rule, c);
    }

    private static bool Matches(Rule rule, Context c)
    {
        if (rule.Parts.Length == 0) return true;
        if (rule.StartAnchor) return MatchFrom(rule, c.Url, 0, 0, exact: true);
        if (!rule.HostAnchor) return MatchFrom(rule, c.Url, 0, 0, exact: false);
        // «||» — початок домену або будь-якого його піддомену
        var end = c.HostStart + c.Host.Length;
        for (var at = c.HostStart; at < end && at < c.Url.Length; at++)
            if ((at == c.HostStart || c.Url[at - 1] == '.') && MatchFrom(rule, c.Url, 0, at, exact: true)) return true;
        return false;
    }

    private static bool MatchFrom(Rule rule, string url, int part, int from, bool exact)
    {
        var last = part == rule.Parts.Length - 1;
        for (var at = from; at <= url.Length; at++)
        {
            var end = MatchPart(rule.Parts[part], url, at);
            if (end >= 0 && (last ? !rule.EndAnchor || end == url.Length : MatchFrom(rule, url, part + 1, end, exact: false))) return true;
            if (exact) return false;
        }
        return false;
    }

    /// <summary>«^» — роздільник: будь-що, крім літер, цифр і «_-.%», або кінець адреси.</summary>
    private static int MatchPart(string part, string url, int at)
    {
        for (var i = 0; i < part.Length; i++, at++)
        {
            if (at >= url.Length) return part[i] == '^' && i == part.Length - 1 ? url.Length : -1;
            if (part[i] == '^' ? char.IsAsciiLetterOrDigit(url[at]) || url[at] is '_' or '-' or '.' or '%' : part[i] != url[at]) return -1;
        }
        return at;
    }

    // ---------- Приховування елементів ----------

    /// <summary>Селектори, які треба сховати на сторінці. names — класи («.x») та ідентифікатори («#x»), що на ній є.</summary>
    public List<string> Hidden(string host, IEnumerable<string> names, bool includeStatic, bool generic)
    {
        host = host.ToLowerInvariant();
        var found = new HashSet<string>(StringComparer.Ordinal);
        if (includeStatic)
        {
            foreach (var key in Domains.Keys(host)) if (_hideOn.TryGetValue(key, out var own)) found.UnionWith(own);
            if (generic) found.UnionWith(_generic);
        }
        if (generic) foreach (var name in names) if (_genericByToken.TryGetValue(name, out var list)) found.UnionWith(list);
        found.ExceptWith(_neverHide);
        foreach (var key in Domains.Keys(host)) if (_showOn.TryGetValue(key, out var shown)) found.ExceptWith(shown);
        return [.. found];
    }
}

/// <summary>Приблизний поділ доменів на сайт і зону без повного списку публічних суфіксів.</summary>
public static class Domains
{
    private static readonly HashSet<string> SecondLevel = new(StringComparer.Ordinal)
    {
        "com", "co", "net", "org", "gov", "edu", "ac", "in", "gob", "nom", "or", "ne", "go",
        "kiev", "kyiv", "lviv", "lv", "odessa", "odesa", "od", "kharkov", "kharkiv", "kh", "dnepr", "dnipro", "dp", "dn", "zp", "pl", "vn", "if", "te", "rv", "cv", "ck", "cn", "km", "ks", "mk", "sm", "uz", "zt", "ua", "pp", "biz",
    };

    /// <summary>news.example.com.ua → example.com.ua</summary>
    public static string Site(string host)
    {
        if (host.Length == 0 || char.IsAsciiDigit(host[^1]) || host[^1] == ']') return host; // IP-адреса
        var labels = host.Split('.');
        if (labels.Length <= 2) return host;
        var zone = labels[^1].Length == 2 && SecondLevel.Contains(labels[^2]) ? 3 : 2;
        return string.Join('.', labels[^Math.Min(zone, labels.Length)..]);
    }

    public static IEnumerable<string> Suffixes(string host)
    {
        yield return host;
        for (var dot = host.IndexOf('.'); dot >= 0; dot = host.IndexOf('.', dot + 1)) yield return host[(dot + 1)..];
    }

    /// <summary>Усі ключі, під якими у фільтрах може бути записано цей хост, разом із «example.*».</summary>
    public static IEnumerable<string> Keys(string host)
    {
        foreach (var suffix in Suffixes(host)) yield return suffix;
        var site = Site(host);
        yield return site.Split('.')[0] + ".*";
    }

    public static bool Covers(string domain, string host) =>
        domain.EndsWith(".*") ? Site(host).Split('.')[0] == domain[..^2]
            : host == domain || (host.Length > domain.Length && host.EndsWith(domain, StringComparison.Ordinal) && host[^(domain.Length + 1)] == '.');
}
