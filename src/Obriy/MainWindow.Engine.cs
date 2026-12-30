using System.Diagnostics;
using System.Text.Json;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media.Imaging;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;
using Obriy.Core;

namespace Obriy;

// Робота з рушієм Chromium (WebView2): створення вкладок, події сторінок, пошук, внутрішні сторінки.
public partial class MainWindow
{
    private CoreWebView2Find? _find;
    private int _findVersion;

    private Task EnsureViewAsync(BrowserTab tab) => tab.InitTask ??= InitViewAsync(tab);

    private async Task InitViewAsync(BrowserTab tab)
    {
        try
        {
            var environment = await _services.GetEnvironmentAsync();
            if (tab.IsClosed) return;
            var options = environment.CreateCoreWebView2ControllerOptions();
            options.IsInPrivateModeEnabled = IsPrivate;

            var view = new WebView2();
            tab.View = view;
            ViewHost.Children.Add(view);
            // Клацнули в сусідню сторінку — тепер працюємо з нею
            view.GotFocus += (_, _) => Dispatcher.BeginInvoke(() => { if (tab == _active?.Partner) Activate(tab); });
            ArrangeViews();
            await view.EnsureCoreWebView2Async(environment, options);
            if (tab.IsClosed) return;

            tab.Core = view.CoreWebView2;
            Configure(tab, tab.Core);
            ArrangeViews();
            if (tab.PendingUrl is { } url)
            {
                tab.PendingUrl = null;
                tab.Core.Navigate(url);
            }
            UpdateToolbar();
        }
        catch (Exception e) when (tab.IsClosed || IsClosing)
        {
            _services.Log(e); // вкладку закрили, поки вона створювалася
        }
        catch (Exception e)
        {
            _services.Log(e);
            tab.PendingUrl ??= tab.Url;
            _services.ResetEnvironment();
            DisposeView(tab);
            if (tab == _active)
                ShowNotice("Не вдалося відкрити вкладку: " + e.Message, "Спробувати ще раз", () => _ = EnsureViewAsync(tab));
        }
    }

    private void DisposeView(BrowserTab tab)
    {
        CloseTools(tab);
        if (tab.View is { } view)
        {
            ViewHost.Children.Remove(view);
            view.Dispose();
        }
        tab.View = null;
        tab.Core = null;
        tab.InitTask = null;
        tab.IsLoading = false;
    }

    private void Navigate(string url)
    {
        if (_active is not { } tab) return;
        if (IsPrivate && AddressParser.InternalPage(url) is not (null or "newtab"))
        {
            App.Current.OpenInNormalWindow([url]);
            return;
        }
        tab.Url = url;
        UpdateAddress(force: true);
        if (tab.Core is null)
        {
            tab.PendingUrl = url;
            _ = EnsureViewAsync(tab);
            return;
        }
        try { tab.Core.Navigate(url); }
        catch (ArgumentException)
        {
            tab.Core.Navigate(AddressParser.SearchUrl(url, _services.Settings.SearchEngine));
        }
        tab.View?.Focus();
    }

    private void Configure(BrowserTab tab, CoreWebView2 core)
    {
        core.Settings.AreHostObjectsAllowed = false;
        core.Settings.AreDevToolsEnabled = false; // замість стандартних — власні, див. DevToolsPanel
        core.SetVirtualHostNameToFolderMapping(AddressParser.InternalHost,
            Path.Combine(AppContext.BaseDirectory, "pages"), CoreWebView2HostResourceAccessKind.DenyCors);
        ApplyEngineSettings(core);
        ConfigureAds(tab, core);

        core.NavigationStarting += (_, _) =>
        {
            tab.IsLoading = true;
            tab.HasCertificateError = false;
            if (tab != _active) return;
            HideNotice();
            CloseFind(focusPage: false);
            UpdateToolbar();
        };
        core.SourceChanged += (_, e) =>
        {
            tab.Url = core.Source;
            if (!e.IsNewDocument) RecordVisit(tab);
            if (tab == _active) UpdateAddress();
            SessionChanged();
        };
        core.NavigationCompleted += (_, e) =>
        {
            tab.IsLoading = false;
            tab.HasCertificateError = e.WebErrorStatus is CoreWebView2WebErrorStatus.CertificateCommonNameIsIncorrect
                or CoreWebView2WebErrorStatus.CertificateExpired or CoreWebView2WebErrorStatus.CertificateIsInvalid
                or CoreWebView2WebErrorStatus.CertificateRevoked or CoreWebView2WebErrorStatus.ClientCertificateContainsErrors;
            if (e.IsSuccess) RecordVisit(tab);
            if (tab != _active) return;
            UpdateToolbar();
            UpdateAddress();
        };
        core.HistoryChanged += (_, _) => { if (tab == _active) UpdateToolbar(); };
        core.DocumentTitleChanged += (_, _) =>
        {
            tab.Title = string.IsNullOrWhiteSpace(core.DocumentTitle) ? AddressParser.HostOf(tab.Url) : core.DocumentTitle;
            if (!IsPrivate && _services.History.SetTitle(tab.Url, tab.Title)) _services.MarkDirty("history");
            if (tab == _active) Title = tab.Title + " — Обрій";
            SessionChanged();
        };
        core.FaviconChanged += async (_, _) => await UpdateIconAsync(tab, core);
        core.IsDocumentPlayingAudioChanged += (_, _) => tab.IsAudible = core.IsDocumentPlayingAudio;
        core.IsMutedChanged += (_, _) => tab.IsMuted = core.IsMuted;
        core.ContainsFullScreenElementChanged += (_, _) => { if (tab == _active) { ArrangeViews(); SetFullScreen(core.ContainsFullScreenElement); } };
        core.WindowCloseRequested += (_, _) => Dispatcher.BeginInvoke(() => CloseTab(tab));
        core.NewWindowRequested += (_, e) => OnNewWindow(tab, e);
        core.DownloadStarting += (_, e) => TrackDownload(e.DownloadOperation);
        core.WebMessageReceived += OnPageMessage;
        core.ContextMenuRequested += (_, e) => AddInspectItem(tab, core, e);
        core.ProcessFailed += (_, e) => Dispatcher.BeginInvoke(() => OnProcessFailed(tab, e.ProcessFailedKind));
    }

    private void ApplyEngineSettings(CoreWebView2 core)
    {
        var settings = _services.Settings;
        core.Settings.IsPasswordAutosaveEnabled = settings.SavePasswords && !IsPrivate;
        core.Settings.IsGeneralAutofillEnabled = !IsPrivate;
        core.Profile.PreferredTrackingPreventionLevel = settings.Tracking switch
        {
            TrackingLevel.None => CoreWebView2TrackingPreventionLevel.None,
            TrackingLevel.Basic => CoreWebView2TrackingPreventionLevel.Basic,
            TrackingLevel.Strict => CoreWebView2TrackingPreventionLevel.Strict,
            _ => CoreWebView2TrackingPreventionLevel.Balanced,
        };
        core.Profile.PreferredColorScheme = settings.Theme switch
        {
            ThemeChoice.Light => CoreWebView2PreferredColorScheme.Light,
            ThemeChoice.Dark => CoreWebView2PreferredColorScheme.Dark,
            _ => CoreWebView2PreferredColorScheme.Auto,
        };
    }

    private void OnSettingsChanged()
    {
        foreach (var tab in Tabs)
        {
            if (tab.Core is not { } core) continue;
            ApplyEngineSettings(core);
            UpdateAdsAllowed(tab, tab.Url);
        }
        RefreshBookmarks();
    }

    private void RecordVisit(BrowserTab tab)
    {
        if (IsPrivate || !AddressParser.IsWeb(tab.Url)) return;
        _services.History.Visit(tab.Url, tab.Core?.DocumentTitle ?? "", DateTimeOffset.Now);
        _services.MarkDirty("history");
    }

    private async Task UpdateIconAsync(BrowserTab tab, CoreWebView2 core)
    {
        try
        {
            if (string.IsNullOrEmpty(core.FaviconUri) || !AddressParser.IsWeb(tab.Url)) { tab.Icon = null; return; }
            using var stream = await core.GetFaviconAsync(CoreWebView2FaviconImageFormat.Png);
            if (stream is null || tab.IsClosed) return;
            using var copy = new MemoryStream();
            await stream.CopyToAsync(copy);
            if (copy.Length == 0) { tab.Icon = null; return; }
            copy.Position = 0;
            var image = new BitmapImage();
            image.BeginInit();
            image.CacheOption = BitmapCacheOption.OnLoad;
            image.StreamSource = copy;
            image.EndInit();
            image.Freeze();
            tab.Icon = image;
        }
        catch (Exception) { tab.Icon = null; } // пошкоджена іконка сайту не варта повідомлення
    }

    private async void OnNewWindow(BrowserTab opener, CoreWebView2NewWindowRequestedEventArgs e)
    {
        if (!e.IsUserInitiated)
        {
            e.Handled = true;
            var url = e.Uri;
            if (opener == _active && AddressParser.IsWeb(url))
                ShowNotice("Заблоковано спливне вікно: " + AddressParser.HostOf(url), "Відкрити", () => AddTab(url, activate: true));
            return;
        }

        if (FilterFor(opener)?.Blocks(e.Uri, opener.PageHost, RequestKind.Popup) == true)
        {
            // Рекламне вікно, яке сайт відкриває на будь-яке клацання
            e.Handled = true;
            CountBlocked(opener);
            return;
        }

        var deferral = e.GetDeferral();
        try
        {
            var background = Keyboard.Modifiers == ModifierKeys.Control;
            var tab = AddTab(null, activate: !background, index: Tabs.IndexOf(opener) + 1);
            if (AddressParser.IsWeb(e.Uri)) { tab.Url = e.Uri; tab.Title = AddressParser.HostOf(e.Uri); }
            if (tab == _active) UpdateAddress(force: true);
            await EnsureViewAsync(tab);
            if (tab.Core is not null) e.NewWindow = tab.Core;
            e.Handled = true;
            FocusPage(tab);
        }
        finally { deferral.Complete(); }
    }

    private void OnProcessFailed(BrowserTab tab, CoreWebView2ProcessFailedKind kind)
    {
        if (tab.IsClosed || IsClosing) return;
        if (kind == CoreWebView2ProcessFailedKind.BrowserProcessExited)
        {
            // Рушій завершився повністю — вкладку треба створити заново.
            tab.PendingUrl = tab.Url;
            DisposeView(tab);
            _services.ResetEnvironment();
            if (tab == _active)
                ShowNotice("Рушій браузера несподівано завершився.", "Відновити вкладку", () => _ = EnsureViewAsync(tab));
        }
        else if (kind is CoreWebView2ProcessFailedKind.RenderProcessExited or CoreWebView2ProcessFailedKind.RenderProcessUnresponsive
                 && tab == _active)
        {
            ShowNotice("Сторінка перестала відповідати.", "Оновити", () => tab.Core?.Reload());
        }
    }

    private void TrackDownload(CoreWebView2DownloadOperation operation)
    {
        if (IsPrivate) return;
        var record = new DownloadRecord { Url = operation.Uri, FilePath = operation.ResultFilePath, StartedAt = DateTimeOffset.Now };
        _services.Downloads.Insert(0, record);
        if (_services.Downloads.Count > 500) _services.Downloads.RemoveRange(500, _services.Downloads.Count - 500);

        void Update()
        {
            record.FilePath = operation.ResultFilePath;
            record.Received = (long)operation.BytesReceived;
            record.Total = (long?)operation.TotalBytesToReceive;
            record.State = operation.State switch
            {
                CoreWebView2DownloadState.Completed => "done",
                CoreWebView2DownloadState.Interrupted => "failed",
                _ => "active",
            };
            _services.MarkDirty("downloads");
        }
        operation.BytesReceivedChanged += (_, _) => Update();
        operation.StateChanged += (_, _) => Update();
        Update();
    }

    private void ZoomBy(double factor)
    {
        if (_active?.View is { } view) view.ZoomFactor = factor == 0 ? 1 : Math.Clamp(view.ZoomFactor * factor, 0.25, 5);
    }

    private async void SavePage()
    {
        if (_active?.Core is { } core) await core.ShowSaveAsUIAsync();
    }

    // ---------- Пошук на сторінці ----------

    private void OpenFind()
    {
        if (_active?.Core is null) return;
        FindRow.Visibility = Visibility.Visible;
        FindBox.Focus();
        FindBox.SelectAll();
        if (FindBox.Text.Length > 0) StartFind();
    }

    private void CloseFind(bool focusPage)
    {
        if (FindRow.Visibility != Visibility.Visible) return;
        _findVersion++;
        FindRow.Visibility = Visibility.Collapsed;
        StopFind();
        if (focusPage) _active?.View?.Focus();
    }

    private void StopFind()
    {
        if (_find is null) return;
        _find.MatchCountChanged -= OnFindChanged;
        _find.ActiveMatchIndexChanged -= OnFindChanged;
        try { _find.Stop(); }
        catch (Exception e) when (e is InvalidOperationException or ObjectDisposedException) { } // вкладку вже закрито
        _find = null;
    }

    private async void StartFind()
    {
        var version = ++_findVersion;
        StopFind();
        FindCount.Text = "";
        if (FindBox.Text.Length == 0 || _active?.Core is not { } core) return;
        var options = core.Environment.CreateFindOptions();
        options.FindTerm = FindBox.Text;
        options.ShouldHighlightAllMatches = true;
        options.SuppressDefaultFindDialog = true;
        var find = core.Find;
        await find.StartAsync(options);
        if (version != _findVersion) return;
        _find = find;
        find.MatchCountChanged += OnFindChanged;
        find.ActiveMatchIndexChanged += OnFindChanged;
        OnFindChanged(null, EventArgs.Empty);
    }

    private void OnFindChanged(object? sender, object e)
    {
        if (_find is null) return;
        FindCount.Text = _find.MatchCount > 0 ? $"{Math.Max(1, _find.ActiveMatchIndex)} з {_find.MatchCount}" : "Немає збігів";
    }

    private void Find_TextChanged(object sender, System.Windows.Controls.TextChangedEventArgs e) => StartFind();
    private void Find_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter) return;
        if (Keyboard.Modifiers == ModifierKeys.Shift) _find?.FindPrevious(); else _find?.FindNext();
        e.Handled = true;
    }
    private void FindPrev_Click(object sender, RoutedEventArgs e) => _find?.FindPrevious();
    private void FindNext_Click(object sender, RoutedEventArgs e) => _find?.FindNext();
    private void FindClose_Click(object sender, RoutedEventArgs e) => CloseFind(focusPage: true);

    // ---------- Внутрішні сторінки ----------

    private async void OnPageMessage(object? sender, CoreWebView2WebMessageReceivedEventArgs e)
    {
        // Команди приймаємо лише від власних сторінок браузера, ніколи — від сайтів.
        if (AddressParser.InternalPage(e.Source) is not { } page || sender is not CoreWebView2 core) return;
        using var message = JsonDocument.Parse(e.WebMessageAsJson);
        var root = message.RootElement;
        if (root.ValueKind != JsonValueKind.Object) return;
        string Text(string name) => root.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString()! : "";

        Guid? Id(string name) => Guid.TryParse(Text(name), out var id) ? id : null;

        var command = Text("cmd");
        if (IsPrivate && command is not ("get" or "open" or "search")) return;
        switch (command)
        {
            case "get":
                Reply(core, page, Text("query"));
                break;
            case "open" when AddressParser.IsNavigable(Text("url")):
                core.Navigate(Text("url"));
                break;
            case "search":
                core.Navigate(AddressParser.Resolve(Text("query"), _services.Settings.SearchEngine));
                break;
            case "removeHistory" when Guid.TryParse(Text("id"), out var id):
                if (_services.History.Remove(id)) _services.MarkDirty("history");
                Reply(core, page, Text("query"));
                break;
            case "addFolder":
                _services.Bookmarks.AddFolder(Text("title"), DateTimeOffset.Now, Id("parent"));
                _services.NotifyBookmarks();
                Reply(core, page, "");
                break;
            case "renameBookmark" when Id("id") is { } id:
                if (_services.Bookmarks.Rename(id, Text("title"))) _services.NotifyBookmarks();
                Reply(core, page, "");
                break;
            case "moveBookmark" when Id("id") is { } id:
                if (_services.Bookmarks.Move(id, Id("parent"), Id("before"))) _services.NotifyBookmarks();
                Reply(core, page, "");
                break;
            case "deleteBookmark" when Id("id") is { } id:
                if (_services.Bookmarks.Delete(id)) _services.NotifyBookmarks();
                Reply(core, page, "");
                break;
            case "allowAds":
                if (_services.Settings.AdsAllowedOn.Remove(Text("host"))) _services.NotifySettings();
                Reply(core, page, "");
                break;
            case "import":
                Reply(core, page, "", await ImportAsync(Text("id"), Text("what")));
                break;
            case "showDownload" when Guid.TryParse(Text("id"), out var id):
                if (_services.Downloads.Find(d => d.Id == id) is { } record && File.Exists(record.FilePath))
                    Process.Start("explorer.exe", $"/select,\"{record.FilePath}\"");
                break;
            case "clearDownloads":
                _services.Downloads.RemoveAll(d => d.State != "active");
                _services.MarkDirty("downloads");
                Reply(core, page, "");
                break;
            case "set":
                if (_services.Settings.TrySet(Text("key"), Text("value"))) _services.NotifySettings();
                Reply(core, page, "");
                break;
            case "checkUpdate": _ = App.Current.Updater.CheckAsync(); break;
            case "installUpdate": App.Current.Updater.RestartNow(); break;
            case "clearHistory":
                _services.History.Clear();
                _services.MarkDirty("history");
                await core.Profile.ClearBrowsingDataAsync(CoreWebView2BrowsingDataKinds.BrowsingHistory);
                Reply(core, page, "", "Історію очищено");
                break;
            case "clearSiteData":
                await core.Profile.ClearBrowsingDataAsync(
                    CoreWebView2BrowsingDataKinds.AllSite | CoreWebView2BrowsingDataKinds.DiskCache);
                Reply(core, page, "", "Cookie та кеш очищено");
                break;
            case "clearPasswords":
                await core.Profile.ClearBrowsingDataAsync(
                    CoreWebView2BrowsingDataKinds.PasswordAutosave | CoreWebView2BrowsingDataKinds.GeneralAutofill);
                Reply(core, page, "", "Збережені паролі та дані форм видалено");
                break;
        }
    }

    private object Look() => new
    {
        style = _services.Settings.Style,
        animate = _services.Settings.AnimateScene,
        isPrivate = IsPrivate,
        palette = IsPrivate ? Palettes.Private : ThemeManager.Current(_services.Settings),
    };

    /// <summary>Передає новий стиль уже відкритим внутрішнім сторінкам.</summary>
    public void UpdateLook()
    {
        if (IsPrivate) ThemeManager.Apply(Resources, Palettes.Private, _services.Settings.Style);
        var json = JsonSerializer.Serialize(new { look = Look() }, JsonFile.Options);
        foreach (var tab in Tabs)
            if (tab.Core is { } core && AddressParser.InternalPage(core.Source) is not null) core.PostWebMessageAsJson(json);
        foreach (var tab in Tabs) tab.Tools?.Command(new { look = Look() });
    }

    private static List<ImportSource> ImportSources()
    {
        try
        {
            return BrowserImport.Find(Environment.ExpandEnvironmentVariables("%LOCALAPPDATA%"), Environment.ExpandEnvironmentVariables("%APPDATA%"));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return []; }
    }

    private async Task<string> ImportAsync(string id, string what)
    {
        if (ImportSources().Find(s => s.Id == id) is not { } source) return "Цей браузер більше не знайдено.";
        try
        {
            if (what == "history")
            {
                var added = _services.History.Import(await Task.Run(() => BrowserImport.History(source, 10_000)));
                _services.MarkDirty("history");
                return $"{source.Browser}: перенесено записів історії — {added}.";
            }
            var count = _services.Bookmarks.Import(source.Browser, await Task.Run(() => BrowserImport.Bookmarks(source)), DateTimeOffset.Now);
            _services.NotifyBookmarks();
            return $"{source.Browser}: перенесено закладок — {count}." + (count > 0 ? $" Вони в папці «{source.Browser}»." : "");
        }
        catch (Exception e)
        {
            _services.Log(e);
            return $"Не вдалося прочитати дані {source.Browser}. Закрийте його та спробуйте ще раз.";
        }
    }

    private static object UpdateInfo()
    {
        var u = App.Current.Updater;
        return new { u.State, u.Percent, u.Error, version = u.NewVersion };
    }

    /// <summary>Стан оновлення змінився: повідомляємо відкриті налаштування та пропонуємо перезапуск.</summary>
    public void ShowUpdate()
    {
        var json = JsonSerializer.Serialize(new { update = UpdateInfo() }, JsonFile.Options);
        foreach (var tab in Tabs)
            if (tab.Core is { } core && AddressParser.InternalPage(core.Source) == "settings") core.PostWebMessageAsJson(json);
        var updater = App.Current.Updater;
        if (updater.State == UpdateState.Ready)
            ShowNotice($"Обрій {updater.NewVersion} завантажено. " + (_services.Settings.AutoUpdate
                ? "Оновлення встановиться, коли ви закриєте браузер." : "Щоб оновитися, перезапустіть браузер."), "Перезапустити зараз", updater.RestartNow);
    }

    private void Reply(CoreWebView2 core, string page, string query, string? notice = null)
    {
        object data = page switch
        {
            "newtab" => new
            {
                isPrivate = IsPrivate,
                engine = _services.Settings.SearchEngine,
                sites = IsPrivate ? [] : _services.History.TopSites(8),
            },
            "history" => _services.History.Search(query, 500),
            "bookmarks" => _services.Bookmarks.Items,
            "reader" => new { article = ArticleFor(Tabs.FirstOrDefault(t => t.Core == core)) },
            "downloads" => _services.Downloads.Select(d => new
            {
                d.Id, d.Url, d.Received, d.Total, d.State, d.StartedAt,
                Name = Path.GetFileName(d.FilePath),
                Exists = File.Exists(d.FilePath),
            }),
            _ => new
            {
                settings = _services.Settings,
                version = Updater.Current.ToString(3),
                update = UpdateInfo(),
                ads = new { rules = App.Current.Ads.Filter?.RuleCount ?? 0, updated = App.Current.Ads.Updated, problem = App.Current.Ads.Problem },
                imports = ImportSources().Select(s => new { s.Id, s.Browser, s.Profile }),
                engineVersion = core.Environment.BrowserVersionString,
            },
        };
        core.PostWebMessageAsJson(JsonSerializer.Serialize(new { page, look = Look(), data, notice }, JsonFile.Options));
    }
}
