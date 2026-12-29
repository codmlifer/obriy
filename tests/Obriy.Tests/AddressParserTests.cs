using Obriy.Core;

namespace Obriy.Tests;

public class AddressParserTests
{
    [Theory]
    [InlineData("example.com", "https://example.com")]
    [InlineData("  example.com/a?b=1 ", "https://example.com/a?b=1")]
    [InlineData("example.com:8443/x", "https://example.com:8443/x")]
    [InlineData("приклад.укр", "https://приклад.укр")]
    [InlineData("http://example.com/", "http://example.com/")]
    [InlineData("localhost:3000", "http://localhost:3000")]
    [InlineData("192.168.0.1/admin", "http://192.168.0.1/admin")]
    [InlineData("[::1]:8080", "http://[::1]:8080")]
    [InlineData("about:blank", "about:blank")]
    [InlineData("C:\\docs\\a.html", "file:///C:/docs/a.html")]
    [InlineData("", "https://obriy.example/newtab.html")]
    [InlineData("obriy://history", "https://obriy.example/history.html")]
    [InlineData("obriy://nope", "https://obriy.example/newtab.html")]
    public void Opens_addresses(string input, string expected) =>
        Assert.Equal(expected, AddressParser.Resolve(input, SearchEngine.Google));

    [Theory]
    [InlineData("погода київ")]
    [InlineData("що таке node.js")]
    [InlineData("3.14")]
    [InlineData("999.999.999.999")]
    [InlineData("слово")]
    [InlineData("javascript:alert(1)")]
    [InlineData("data:text/html,hi")]
    [InlineData("user@example.com")]
    public void Searches_everything_else(string input) =>
        Assert.Equal("https://duckduckgo.com/?q=" + Uri.EscapeDataString(input),
            AddressParser.Resolve(input, SearchEngine.DuckDuckGo));

    [Theory]
    [InlineData("https://obriy.example/settings.html", "settings")]
    [InlineData("https://obriy.example/unknown.html", null)]
    [InlineData("http://obriy.example/settings.html", null)]
    [InlineData("https://obriy.example.evil.com/settings.html", null)]
    [InlineData("https://obriy.example@evil.com/settings.html", null)]
    [InlineData("https://obriy.example:444/settings.html", null)]
    [InlineData(null, null)]
    public void Recognises_only_own_pages(string? url, string? page) =>
        Assert.Equal(page, AddressParser.InternalPage(url));

    [Theory]
    [InlineData("https://obriy.example/newtab.html", "")]
    [InlineData("https://obriy.example/history.html", "obriy://history")]
    [InlineData("https://example.com/", "https://example.com/")]
    public void Displays(string url, string text) => Assert.Equal(text, AddressParser.ToDisplay(url));
}
