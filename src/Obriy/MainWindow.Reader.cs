using System.Text.Json;
using System.Windows;
using Obriy.Core;

namespace Obriy;

// Режим читання: сценарій збирає статтю як дані, а власна сторінка показує їх без вмісту сайту.
public partial class MainWindow
{
    private static string? _readerScript;

    private async void ToggleReader()
    {
        if (_active is not { Core: { } core } tab) return;
        if (AddressParser.InternalPage(tab.Url) == "reader") { if (core.CanGoBack) core.GoBack(); return; }
        if (!AddressParser.IsWeb(tab.Url)) return;
        try
        {
            _readerScript ??= await File.ReadAllTextAsync(Path.Combine(AppContext.BaseDirectory, "pages", "reader-extract.js"));
            var url = tab.Url;
            var article = await core.ExecuteScriptAsync(_readerScript);
            if (tab.IsClosed || tab.Url != url) return;
            using var parsed = JsonDocument.Parse(article);
            if (parsed.RootElement.ValueKind != JsonValueKind.Object)
            {
                if (tab == _active) ShowNotice("На цій сторінці не знайшлося статті для читання.", "Зрозуміло", () => { });
                return;
            }
            tab.Article = article;
            tab.ArticleUrl = url;
            core.Navigate(AddressParser.InternalUrl("reader") + "?url=" + Uri.EscapeDataString(url));
        }
        catch (Exception e) when (e is InvalidOperationException or JsonException or IOException) { _services.Log(e); }
    }

    private void Reader_Click(object sender, RoutedEventArgs e) => ToggleReader();

    private void UpdateReader()
    {
        var reading = AddressParser.InternalPage(_active?.Url) == "reader";
        ReaderBtn.Visibility = reading || AddressParser.IsWeb(_active?.Url) ? Visibility.Visible : Visibility.Collapsed;
        ReaderBtn.ToolTip = reading ? "Повернутися до сторінки (F9)" : "Режим читання (F9)";
        ReaderBtn.SetResourceReference(ForegroundProperty, reading ? "Accent" : "Muted");
    }

    /// <summary>Статтю віддаємо, лише якщо сторінка читання відкрита саме для неї.</summary>
    private static object? ArticleFor(BrowserTab? tab)
    {
        if (tab?.Article is null || tab.Core is null) return null;
        var expected = AddressParser.InternalUrl("reader") + "?url=" + Uri.EscapeDataString(tab.ArticleUrl);
        return tab.Core.Source == new Uri(expected).AbsoluteUri || tab.Core.Source == expected ? JsonDocument.Parse(tab.Article).RootElement : null;
    }
}
