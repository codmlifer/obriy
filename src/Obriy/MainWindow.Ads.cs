using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Microsoft.Web.WebView2.Core;
using Obriy.Core;

namespace Obriy;

// Блокування реклами: запити вкладки, приховування рекламних блоків, кнопка в адресному рядку.
public partial class MainWindow
{
    private static readonly (CoreWebView2WebResourceContext Context, RequestKind Kind)[] Watched =
    [
        (CoreWebView2WebResourceContext.Script, RequestKind.Script), (CoreWebView2WebResourceContext.Image, RequestKind.Image),
        (CoreWebView2WebResourceContext.XmlHttpRequest, RequestKind.Xhr), (CoreWebView2WebResourceContext.Fetch, RequestKind.Xhr),
        (CoreWebView2WebResourceContext.Media, RequestKind.Media), (CoreWebView2WebResourceContext.Ping, RequestKind.Ping),
        (CoreWebView2WebResourceContext.Other, RequestKind.Other),
    ];

    private const string CollectNames = """
        (()=>{const n=new Set();for(const e of document.querySelectorAll('[class],[id]')){if(e.id)n.add('#'+e.id);
        for(const c of e.classList)n.add('.'+c);if(n.size>6000)break}return [...n]})()
        """;
    // Кожен селектор — окреме правило: одне незрозуміле не скасовує решту
    private const string HideScript = """
        (list=>{const sheet=new CSSStyleSheet();for(const s of list)try{sheet.insertRule(s+'{display:none!important}',sheet.cssRules.length)}catch{}
        document.adoptedStyleSheets=[...document.adoptedStyleSheets,sheet]})(
        """;

    private bool _shieldQueued;

    private AdFilter? FilterFor(BrowserTab tab) => tab.AdsAllowed ? null : App.Current.Ads.Filter;

    private void ConfigureAds(BrowserTab tab, CoreWebView2 core)
    {
        foreach (var (context, _) in Watched)
            core.AddWebResourceRequestedFilter("http*", context, CoreWebView2WebResourceRequestSourceKinds.All);
        core.WebResourceRequested += (_, e) =>
        {
            if (FilterFor(tab) is not { } filter || !AddressParser.IsWeb(tab.Url)) return;
            var kind = Array.Find(Watched, w => w.Context == e.ResourceContext).Kind;
            if (kind == 0 || !filter.Blocks(e.Request.Uri, tab.PageHost, kind)) return;
            e.Response = core.Environment.CreateWebResourceResponse(null, 403, "Blocked", "Access-Control-Allow-Origin: *");
            CountBlocked(tab);
        };
        core.FrameNavigationStarting += (_, e) =>
        {
            if (FilterFor(tab) is not { } filter || !filter.Blocks(e.Uri, tab.PageHost, RequestKind.Subdocument)) return;
            e.Cancel = true;
            CountBlocked(tab);
        };
        core.NavigationStarting += (_, e) =>
        {
            tab.Blocked = 0;
            UpdateAdsAllowed(tab, e.Uri);
        };
        core.ContentLoading += (_, _) => _ = HideAdsAsync(tab, core, names: false);
        core.DOMContentLoaded += (_, _) => _ = HideAdsAsync(tab, core, names: true);
        core.NavigationCompleted += async (_, _) =>
        {
            UpdateAdsAllowed(tab, core.Source); // перехід міг виявитися завантаженням файлу, а сторінка лишилася та сама
            await HideAdsAsync(tab, core, names: true);
            await Task.Delay(2500); // частина реклами з'являється вже після завантаження
            if (!tab.IsClosed) await HideAdsAsync(tab, core, names: true);
        };
    }

    private void UpdateAdsAllowed(BrowserTab tab, string url)
    {
        tab.PageHost = Uri.TryCreate(url, UriKind.Absolute, out var uri) ? uri.IdnHost : "";
        tab.AdsAllowed = _services.Settings.AdsAllowedOn.Contains(AddressParser.HostOf(url))
                         || App.Current.Ads.Filter?.Exempts(url, RequestKind.Document) == true;
        if (tab == _active) UpdateShield();
    }

    private void CountBlocked(BrowserTab tab)
    {
        tab.Blocked++;
        if (tab != _active || _shieldQueued) return;
        _shieldQueued = true;
        Dispatcher.BeginInvoke(DispatcherPriority.Background, () => { _shieldQueued = false; UpdateShield(); });
    }

    private async Task HideAdsAsync(BrowserTab tab, CoreWebView2 core, bool names)
    {
        try
        {
            var host = tab.PageHost;
            if (FilterFor(tab) is not { } filter || !AddressParser.IsWeb(core.Source) || filter.Exempts(core.Source, RequestKind.ElemHide)) return;
            var generic = !filter.Exempts(core.Source, RequestKind.GenericHide);
            if (names && !generic) return;
            var found = names ? JsonSerializer.Deserialize<List<string>>(await core.ExecuteScriptAsync(CollectNames)) ?? [] : [];
            if (names) found.RemoveAll(n => !tab.SeenNames.Add(n)); else tab.SeenNames.Clear();
            var selectors = filter.Hidden(host, found, includeStatic: !names, generic);
            if (selectors.Count == 0 || tab.IsClosed || tab.PageHost != host) return;
            await core.ExecuteScriptAsync(HideScript + JsonSerializer.Serialize(selectors) + ")");
        }
        catch (Exception e) when (e is InvalidOperationException or JsonException or System.Runtime.InteropServices.COMException) { } // сторінку вже закрито або змінено
    }

    private void UpdateShield()
    {
        var web = _active is not null && AddressParser.IsWeb(_active.Url);
        ShieldBtn.Visibility = web && _services.Settings.BlockAds ? Visibility.Visible : Visibility.Collapsed;
        if (!web) return;
        ShieldBtn.Opacity = _active!.AdsAllowed ? .45 : 1;
        ShieldCount.Text = _active.AdsAllowed || _active.Blocked == 0 ? "" : _active.Blocked > 999 ? "999+" : _active.Blocked.ToString();
        ShieldBtn.ToolTip = _active.AdsAllowed ? "Блокування реклами на цьому сайті вимкнено" : $"Заблоковано на сторінці: {_active.Blocked}";
    }

    private void Shield_Click(object sender, RoutedEventArgs e)
    {
        if (_active is not { } tab || !AddressParser.IsWeb(tab.Url)) return;
        var host = AddressParser.HostOf(tab.Url);
        var allowedByUser = _services.Settings.AdsAllowedOn.Contains(host);
        var menu = new ContextMenu();
        menu.Items.Add(new MenuItem
        {
            IsEnabled = false,
            Header = App.Current.Ads.Filter is null ? "Списки фільтрів ще завантажуються"
                : allowedByUser ? "Реклама на цьому сайті дозволена" : tab.AdsAllowed ? "Списки фільтрів не радять блокувати цей сайт" : $"Заблоковано на сторінці: {tab.Blocked}",
        });
        menu.Items.Add(Item(allowedByUser ? "Блокувати рекламу на " + host : "Не блокувати на " + host, () =>
        {
            if (!_services.Settings.AdsAllowedOn.Remove(host)) _services.Settings.AdsAllowedOn.Add(host);
            _services.NotifySettings();
            tab.Core?.Reload();
        }));
        menu.Items.Add(Item("Налаштування блокування", () => OpenPage("settings")));
        ShowMenu(menu, ShieldBtn);
    }
}
