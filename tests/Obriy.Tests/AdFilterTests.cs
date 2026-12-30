using Obriy.Core;

namespace Obriy.Tests;

public class AdFilterTests
{
    private static bool Blocks(string rules, string url, string page = "site.com.ua", RequestKind kind = RequestKind.Script) =>
        AdFilter.Parse(rules.Split('\n')).Blocks(url, page, kind);

    [Theory]
    [InlineData("||ads.com^", "https://ads.com/a.js", true)]
    [InlineData("||ads.com^", "https://cdn.ads.com/a.js", true)]
    [InlineData("||ads.com^", "https://notads.com/a.js", false)]
    [InlineData("||ads.com^", "https://ads.com.ua/a.js", false)]
    [InlineData("||ads.com^", "https://site.com/?u=ads.com/", false)]
    [InlineData("||cdn.com/ads/*.js", "https://cdn.com/ads/x/y.js", true)]
    [InlineData("||cdn.com/ads/*.js", "https://cdn.com/lib/y.js", false)]
    [InlineData("/banner/*/img^", "https://a.com/banner/1/img?x", true)]
    [InlineData("/banner/*/img^", "https://a.com/banner/1/img", true)]
    [InlineData("/banner/*/img^", "https://a.com/banner/1/imgs", false)]
    [InlineData("|https://a.com/x|", "https://a.com/x", true)]
    [InlineData("|https://a.com/x|", "https://a.com/xy", false)]
    [InlineData("-advert-", "https://a.com/my-advert-1.js", true)]
    [InlineData("&ad_box=", "https://a.com/?q=1&AD_BOX=2", true)]
    [InlineData("||ads.*/pixel", "https://ads.net/pixel", true)]
    public void Matches_addresses(string rule, string url, bool expected) => Assert.Equal(expected, Blocks(rule, url));

    [Fact]
    public void Respects_options()
    {
        Assert.False(Blocks("||x.com^$image", "https://x.com/a"));
        Assert.True(Blocks("||x.com^$image", "https://x.com/a", kind: RequestKind.Image));
        Assert.False(Blocks("||x.com^$~script", "https://x.com/a"));
        Assert.False(Blocks("||x.com^$third-party", "https://x.com/a", "news.x.com"));
        Assert.True(Blocks("||x.com^$third-party", "https://x.com/a"));
        Assert.True(Blocks("/ad.js$domain=site.com.ua|other.com", "https://x.com/ad.js"));
        Assert.True(Blocks("/ad.js$domain=site.*", "https://x.com/ad.js"));
        Assert.False(Blocks("/ad.js$domain=other.com", "https://x.com/ad.js"));
        Assert.False(Blocks("/ad.js$domain=~site.com.ua", "https://x.com/ad.js"));
        Assert.False(Blocks("||x.com^$popup", "https://x.com/a"));
        Assert.True(Blocks("||x.com^$popup", "https://x.com/a", kind: RequestKind.Popup));
        Assert.False(Blocks("||x.com^$redirect=noop.js", "https://x.com/a")); // невідома дія — не вгадуємо
        Assert.False(Blocks("||x.com^$document", "https://x.com/a"));
    }

    [Fact]
    public void Exceptions_win_unless_rule_is_important()
    {
        Assert.False(Blocks("||x.com^\n@@||x.com/ok.js", "https://x.com/ok.js"));
        Assert.True(Blocks("||x.com^$important\n@@||x.com/ok.js", "https://x.com/ok.js"));
        var filter = AdFilter.Parse(["@@||bank.ua^$document", "@@||news.ua^$generichide"]);
        Assert.True(filter.Exempts("https://bank.ua/", RequestKind.Document));
        Assert.False(filter.Exempts("https://news.ua/", RequestKind.Document));
        Assert.True(filter.Exempts("https://news.ua/a", RequestKind.GenericHide));
    }

    [Fact]
    public void Hides_elements_by_site_and_by_names_on_page()
    {
        var filter = AdFilter.Parse(["##.ad-box", "###promo > a", "##a[href*=\"ads\"]", "news.ua##.side", "news.ua#@#.ad-box", "~shop.ua##.sale",
            "x.com#?#div:has-text(Ad)", "x.com##+js(noop)", "x.com##div:style(top:0)"]);
        List<string> Hidden(string host, params string[] names) => [.. filter.Hidden(host, names, true, true).Order(StringComparer.Ordinal)];
        Assert.Equal(["#promo > a", ".ad-box", "a[href*=\"ads\"]"], Hidden("a.com", ".ad-box", "#promo", ".other"));
        Assert.Equal([".side", "a[href*=\"ads\"]"], Hidden("www.news.ua", ".ad-box"));
        Assert.Equal(["a[href*=\"ads\"]"], Hidden("shop.ua", ".sale"));
        Assert.Equal(["a[href*=\"ads\"]"], Hidden("x.com"));
    }

    [Theory]
    [InlineData("a.b.example.com", "example.com")]
    [InlineData("news.example.com.ua", "example.com.ua")]
    [InlineData("example.ua", "example.ua")]
    [InlineData("127.0.0.1", "127.0.0.1")]
    public void Finds_site(string host, string site) => Assert.Equal(site, Domains.Site(host));
}
