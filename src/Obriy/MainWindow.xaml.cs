using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shell;
using System.Windows.Threading;
using Obriy.Core;

namespace Obriy;

/// <summary>Вікно браузера: вигляд, кнопки й клавіші. Робота з рушієм — у MainWindow.Engine.cs.</summary>
public partial class MainWindow : Window
{
    private readonly BrowserServices _services;
    private readonly Stack<string> _closedTabs = new();
    private readonly DispatcherTimer _sessionTimer = new() { Interval = TimeSpan.FromSeconds(3) };
    private readonly WindowChrome _chrome;
    private BrowserTab? _active;
    private BrowserTab? _dragTab;
    private Point _dragStart;
    private Action? _noticeAction;
    private bool _settingAddress;
    private bool _addressEdited; // користувач друкує в адресному рядку — не перебиваємо його
    private bool _fullScreen;
    private WindowState _stateBeforeFullScreen;

    public ObservableCollection<BrowserTab> Tabs { get; } = [];
    public bool IsPrivate { get; }
    public bool IsClosing { get; private set; }

    public MainWindow(BrowserServices services, bool isPrivate, SessionWindow? session, IReadOnlyList<string> urls)
    {
        _services = services;
        IsPrivate = isPrivate;
        InitializeComponent();
        _chrome = WindowChrome.GetWindowChrome(this);
        TabItems.ItemsSource = Tabs;

        if (isPrivate)
        {
            ThemeManager.Apply(Resources, Palettes.Private, services.Settings.Style);
            PrivateBadge.Visibility = Visibility.Visible;
        }

        var area = SystemParameters.WorkArea;
        Width = Math.Clamp(services.Settings.WindowWidth, MinWidth, Math.Max(MinWidth, area.Width));
        Height = Math.Clamp(services.Settings.WindowHeight, MinHeight, Math.Max(MinHeight, area.Height));
        if (services.Settings.WindowMaximized) WindowState = WindowState.Maximized;

        services.SettingsChanged += OnSettingsChanged;
        services.BookmarksChanged += RefreshBookmarks;
        RefreshBookmarks();

        _sessionTimer.Tick += (_, _) => { _sessionTimer.Stop(); App.Current.SaveSession(); };
        StateChanged += (_, _) => UpdateFrame();
        SizeChanged += (_, _) => { UpdateFrame(); };
        LocationChanged += (_, _) => SuggestPopup.IsOpen = false;
        Deactivated += (_, _) => SuggestPopup.IsOpen = false;
        PreviewKeyDown += OnShortcut;

        // Рушієві потрібне справжнє вікно, тому вкладки відкриваємо після його появи.
        Loaded += (_, _) =>
        {
            UpdateFrame();
            if (session is not null)
            {
                foreach (var saved in session.Tabs)
                    Tabs.Add(new BrowserTab
                    {
                        PendingUrl = saved.Url,
                        Url = saved.Url,
                        Title = saved.Title.Length > 0 ? saved.Title : AddressParser.HostOf(saved.Url),
                    });
                if (urls.Count == 0 && Tabs.Count > 0)
                    Activate(Tabs[Math.Clamp(session.Active, 0, Tabs.Count - 1)]);
            }
            foreach (var url in urls) AddTab(url, activate: true);
            if (Tabs.Count == 0) OpenNewTab();
        };
    }

    // ---------- Вкладки ----------

    public BrowserTab AddTab(string? url, bool activate, int? index = null)
    {
        var tab = new BrowserTab { PendingUrl = url, Url = url ?? "" };
        if (AddressParser.IsWeb(url)) tab.Title = AddressParser.HostOf(url!);
        Tabs.Insert(Math.Clamp(index ?? Tabs.Count, 0, Tabs.Count), tab);
        if (activate) Activate(tab);
        else _ = EnsureViewAsync(tab);
        SessionChanged();
        return tab;
    }

    private void OpenNewTab()
    {
        AddTab(AddressParser.InternalUrl("newtab"), activate: true);
        FocusAddress();
    }

    private void Activate(BrowserTab tab)
    {
        if (_active == tab) return;
        CloseFind(focusPage: false);
        HideNotice();
        if (_active is not null) _active.IsActive = false;
        _active = tab;
        tab.IsActive = true;
        _ = EnsureViewAsync(tab);
        ArrangeViews();
        ArrangeTools();
        UpdateAddress(force: true);
        UpdateToolbar();
        FocusPage(tab);
        SessionChanged();
    }

    private void FocusPage(BrowserTab tab) => Dispatcher.BeginInvoke(DispatcherPriority.Input, () =>
    {
        if (tab == _active && tab.Core is not null) tab.View?.Focus();
    });

    private void CloseTab(BrowserTab tab)
    {
        var index = Tabs.IndexOf(tab);
        if (index < 0) return;
        if (!IsPrivate && AddressParser.IsWeb(tab.Url)) _closedTabs.Push(tab.Url);
        if (Tabs.Count == 1) { Close(); return; }

        if (tab == _active) Activate(Tabs[index == Tabs.Count - 1 ? index - 1 : index + 1]);
        Tabs.Remove(tab);
        tab.IsClosed = true;
        DisposeView(tab);
        SessionChanged();
    }

    private void SwitchBy(int step)
    {
        if (_active is null) return;
        Activate(Tabs[(Tabs.IndexOf(_active) + step + Tabs.Count) % Tabs.Count]);
    }

    private void ReopenClosedTab()
    {
        if (_closedTabs.TryPop(out var url)) AddTab(url, activate: true);
    }

    private void SessionChanged()
    {
        if (IsPrivate) return;
        _sessionTimer.Stop();
        _sessionTimer.Start();
    }

    public SessionWindow Snapshot()
    {
        var saved = Tabs.Where(t => AddressParser.IsNavigable(t.Url)).ToList();
        return new SessionWindow
        {
            Tabs = saved.Select(t => new SessionTab { Url = t.Url, Title = t.Title }).ToList(),
            Active = _active is null ? 0 : Math.Max(0, saved.IndexOf(_active)),
        };
    }

    private void Tab_MouseDown(object sender, MouseButtonEventArgs e)
    {
        var tab = (BrowserTab)((FrameworkElement)sender).DataContext;
        Activate(tab);
        _dragTab = tab;
        _dragStart = e.GetPosition(TabItems);
        e.Handled = true;
    }

    private void Tab_AnyMouseDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton != MouseButton.Middle) return;
        CloseTab((BrowserTab)((FrameworkElement)sender).DataContext);
        e.Handled = true;
    }

    private void Tabs_MouseMove(object sender, MouseEventArgs e)
    {
        if (_dragTab is null) return;
        if (e.LeftButton != MouseButtonState.Pressed) { _dragTab = null; return; }
        var x = e.GetPosition(TabItems).X;
        if (!TabItems.IsMouseCaptured)
        {
            if (Math.Abs(x - _dragStart.X) < 8) return;
            TabItems.CaptureMouse();
        }
        var target = Math.Clamp((int)(x / (TabItems.ActualWidth / Tabs.Count)), 0, Tabs.Count - 1);
        var current = Tabs.IndexOf(_dragTab);
        if (current >= 0 && target != current) { Tabs.Move(current, target); SessionChanged(); }
    }

    private void Tabs_MouseUp(object sender, MouseButtonEventArgs e)
    {
        _dragTab = null;
        if (TabItems.IsMouseCaptured) TabItems.ReleaseMouseCapture();
    }

    private void Tabs_LostCapture(object sender, MouseEventArgs e)
    {
        if (e.OriginalSource == TabItems) _dragTab = null;
    }

    private void TabClose_Click(object sender, RoutedEventArgs e) => CloseTab((BrowserTab)((FrameworkElement)sender).DataContext);

    private void TabMute_Click(object sender, RoutedEventArgs e)
    {
        var tab = (BrowserTab)((FrameworkElement)sender).DataContext;
        if (tab.Core is not null) tab.Core.IsMuted = !tab.Core.IsMuted;
    }

    private void NewTab_Click(object sender, RoutedEventArgs e) => OpenNewTab();

    // ---------- Адресний рядок ----------

    public sealed record SuggestItem(string Glyph, string Title, string Detail, string Url);

    private void FocusAddress() => Dispatcher.BeginInvoke(DispatcherPriority.Input, () =>
    {
        AddressBox.Focus();
        AddressBox.SelectAll();
    });

    private void UpdateAddress(bool force = false)
    {
        if (_active is null) return;
        if (force || !AddressBox.IsKeyboardFocusWithin || !_addressEdited)
        {
            _addressEdited = false;
            _settingAddress = true;
            AddressBox.Text = AddressParser.ToDisplay(_active.Url);
            _settingAddress = false;
            SuggestPopup.IsOpen = false;
        }
        Title = _active.Title + " — Обрій";

        var url = _active.Url;
        var web = AddressParser.IsWeb(url);
        var unsafeSite = web && (_active.HasCertificateError || url.StartsWith("http://", StringComparison.OrdinalIgnoreCase));
        SecurityIcon.Text = unsafeSite ? "\uE7BA" : web ? "\uE72E" : "\uE721";
        SecurityIcon.ToolTip = unsafeSite ? "З'єднання не захищене. Не вводьте тут паролі й дані картки."
            : web ? "З'єднання із сайтом захищене" : null;
        SecurityIcon.SetResourceReference(TextBlock.ForegroundProperty, unsafeSite ? "Danger" : "Muted");
        SecurityText.Text = "Не захищено";
        SecurityText.Visibility = unsafeSite ? Visibility.Visible : Visibility.Collapsed;
        UpdateStar();
    }

    private void UpdateStar()
    {
        var url = _active?.Url;
        var marked = _services.Bookmarks.Contains(url);
        StarBtn.Visibility = AddressParser.IsWeb(url) ? Visibility.Visible : Visibility.Hidden;
        StarBtn.Content = marked ? "\uE735" : "\uE734";
        StarBtn.ToolTip = marked ? "Прибрати із закладок (Ctrl+D)" : "Додати до закладок (Ctrl+D)";
        StarBtn.SetResourceReference(ForegroundProperty, marked ? "Accent" : "Muted");
    }

    private void Address_TextChanged(object sender, TextChangedEventArgs e)
    {
        AddressHint.Visibility = AddressBox.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        if (_settingAddress || !AddressBox.IsKeyboardFocusWithin) return;
        _addressEdited = true;

        var text = AddressBox.Text.Trim();
        if (text.Length == 0) { SuggestPopup.IsOpen = false; return; }
        var target = AddressParser.Resolve(text, _services.Settings.SearchEngine);
        var isSearch = target == AddressParser.SearchUrl(text, _services.Settings.SearchEngine);
        var items = new List<SuggestItem>
        {
            new(isSearch ? "\uE721" : "\uE774", text, isSearch ? "Шукати в " + _services.Settings.SearchEngine : "Відкрити", target),
        };
        if (!IsPrivate)
            items.AddRange(Suggestions.Find(text, _services.Bookmarks, _services.History, 7)
                .Select(s => new SuggestItem(s.IsBookmark ? "\uE735" : "\uE81C", s.Title.Length > 0 ? s.Title : s.Url, s.Url, s.Url)));
        SuggestList.ItemsSource = items;
        SuggestList.SelectedIndex = 0;
        SuggestPopup.IsOpen = true;
    }

    private void Address_KeyDown(object sender, KeyEventArgs e)
    {
        var key = e.Key == Key.System ? e.SystemKey : e.Key;
        switch (key)
        {
            case Key.Enter:
                var picked = SuggestPopup.IsOpen ? (SuggestList.SelectedItem as SuggestItem)?.Url : null;
                var url = picked ?? AddressParser.Resolve(AddressBox.Text, _services.Settings.SearchEngine);
                SuggestPopup.IsOpen = false;
                if (Keyboard.Modifiers == ModifierKeys.Alt) AddTab(url, activate: true);
                else Navigate(url);
                e.Handled = true;
                break;
            case Key.Down or Key.Up when SuggestPopup.IsOpen:
                var count = SuggestList.Items.Count;
                SuggestList.SelectedIndex = (SuggestList.SelectedIndex + (key == Key.Down ? 1 : -1) + count) % count;
                SuggestList.ScrollIntoView(SuggestList.SelectedItem);
                e.Handled = true;
                break;
            case Key.Escape:
                if (SuggestPopup.IsOpen) SuggestPopup.IsOpen = false;
                else { UpdateAddress(force: true); AddressBox.SelectAll(); }
                e.Handled = true;
                break;
        }
    }

    private void Suggest_MouseDown(object sender, MouseButtonEventArgs e)
    {
        var context = (e.OriginalSource as FrameworkElement)?.DataContext
                      ?? (e.OriginalSource as FrameworkContentElement)?.DataContext;
        if (context is not SuggestItem item) return;
        SuggestPopup.IsOpen = false;
        e.Handled = true;
        Navigate(item.Url);
    }

    private void Address_MouseDown(object sender, MouseButtonEventArgs e)
    {
        if (AddressBox.IsKeyboardFocusWithin) return;
        AddressBox.Focus();
        e.Handled = true;
    }

    private void Address_GotFocus(object sender, KeyboardFocusChangedEventArgs e)
    {
        AddressField.SetResourceReference(Border.BorderBrushProperty, "Accent");
        AddressBox.SelectAll();
    }

    private void Address_LostFocus(object sender, KeyboardFocusChangedEventArgs e)
    {
        AddressField.SetResourceReference(Border.BorderBrushProperty, "Field");
        SuggestPopup.IsOpen = false;
    }

    // ---------- Закладки ----------

    private void RefreshBookmarks()
    {
        BookmarkItems.ItemsSource = _services.Bookmarks.Items.ToList();
        BookmarksRow.Visibility = !_fullScreen && _services.Settings.ShowBookmarksBar && _services.Bookmarks.Items.Count > 0
            ? Visibility.Visible : Visibility.Collapsed;
        UpdateStar();
    }

    private void ToggleBookmark()
    {
        if (_active is null || !AddressParser.IsWeb(_active.Url)) return;
        _services.Bookmarks.Toggle(_active.Url, _active.Title, DateTimeOffset.Now);
        _services.NotifyBookmarks();
    }

    private static Bookmark BookmarkOf(object sender) => (Bookmark)((FrameworkElement)sender).DataContext;

    private void OpenBookmark(Bookmark bookmark, bool newTab)
    {
        if (!AddressParser.IsNavigable(bookmark.Url)) return;
        if (newTab) AddTab(bookmark.Url, activate: false);
        else Navigate(bookmark.Url);
    }

    private void Star_Click(object sender, RoutedEventArgs e) => ToggleBookmark();
    private void Bookmark_Click(object sender, RoutedEventArgs e) =>
        OpenBookmark(BookmarkOf(sender), Keyboard.Modifiers.HasFlag(ModifierKeys.Control));
    private void BookmarkOpenTab_Click(object sender, RoutedEventArgs e) => OpenBookmark(BookmarkOf(sender), true);
    private void Bookmark_MouseDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton == MouseButton.Middle) OpenBookmark(BookmarkOf(sender), true);
    }
    private void BookmarkRemove_Click(object sender, RoutedEventArgs e)
    {
        _services.Bookmarks.Remove(BookmarkOf(sender).Url);
        _services.NotifyBookmarks();
    }
    private void Bookmarks_Wheel(object sender, MouseWheelEventArgs e)
    {
        var scroll = (ScrollViewer)sender;
        scroll.ScrollToHorizontalOffset(scroll.HorizontalOffset - e.Delta);
        e.Handled = true;
    }

    // ---------- Панель і меню ----------

    private void UpdateToolbar()
    {
        BackBtn.IsEnabled = _active?.Core?.CanGoBack == true;
        ForwardBtn.IsEnabled = _active?.Core?.CanGoForward == true;
        var loading = _active?.IsLoading == true;
        ReloadBtn.Content = loading ? "\uE711" : "\uE72C";
        ReloadBtn.ToolTip = loading ? "Зупинити (Esc)" : "Оновити (Ctrl+R)";
        AnimateHorizon(loading);
    }

    private void AnimateHorizon(bool on)
    {
        if (on == (HorizonGlow.Visibility == Visibility.Visible)) return;
        HorizonGlow.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
        var shift = (TranslateTransform)HorizonGlow.RenderTransform;
        shift.BeginAnimation(TranslateTransform.XProperty, !on ? null
            : SystemParameters.ClientAreaAnimation
                ? new DoubleAnimation(-240, ActualWidth, TimeSpan.FromSeconds(1.3)) { RepeatBehavior = RepeatBehavior.Forever }
                : null);
    }

    private void Back_Click(object sender, RoutedEventArgs e) => _active?.Core?.GoBack();
    private void Forward_Click(object sender, RoutedEventArgs e) => _active?.Core?.GoForward();
    private void Reload_Click(object sender, RoutedEventArgs e)
    {
        if (_active?.IsLoading == true) _active.Core?.Stop();
        else _active?.Core?.Reload();
    }
    private void Home_Click(object sender, RoutedEventArgs e) => GoHome();
    private void GoHome() => Navigate(AddressParser.Resolve(_services.Settings.HomePage, _services.Settings.SearchEngine));
    private void Downloads_Click(object sender, RoutedEventArgs e)
    {
        if (_active?.Core is not { } core) return;
        if (core.IsDefaultDownloadDialogOpen) core.CloseDefaultDownloadDialog();
        else core.OpenDefaultDownloadDialog();
    }

    private void Menu_Click(object sender, RoutedEventArgs e)
    {
        var menu = new ContextMenu { PlacementTarget = MenuBtn, Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom };
        void Item(string text, string keys, Action action, bool enabled = true)
        {
            var item = new MenuItem { Header = text, InputGestureText = keys, IsEnabled = enabled };
            item.Click += (_, _) => action();
            menu.Items.Add(item);
        }
        var ready = _active?.Core is not null;
        Item("Нова вкладка", "Ctrl+T", OpenNewTab);
        Item("Нове вікно", "Ctrl+N", () => App.Current.OpenWindow(false, []));
        Item("Нове приватне вікно", "Ctrl+Shift+N", () => App.Current.OpenWindow(true, []));
        Item("Відкрити закриту вкладку", "Ctrl+Shift+T", ReopenClosedTab, _closedTabs.Count > 0);
        menu.Items.Add(new Separator());
        Item("Історія", "Ctrl+H", () => OpenPage("history"));
        Item("Завантаження", "Ctrl+J", () => OpenPage("downloads"));
        Item("Закладки", "Ctrl+Shift+O", () => OpenPage("bookmarks"));
        menu.Items.Add(new Separator());
        Item("Збільшити масштаб", "Ctrl++", () => ZoomBy(1.1), ready);
        Item("Зменшити масштаб", "Ctrl+−", () => ZoomBy(1 / 1.1), ready);
        Item("Звичайний масштаб", "Ctrl+0", () => ZoomBy(0), ready);
        Item("На весь екран", "F11", ToggleFullScreen);
        menu.Items.Add(new Separator());
        Item("Знайти на сторінці", "Ctrl+F", OpenFind, ready);
        Item("Друк", "Ctrl+P", () => _active?.Core?.ShowPrintUI(), ready);
        Item("Зберегти сторінку", "Ctrl+S", SavePage, ready);
        Item("Інструменти розробника", "F12", ToggleTools, ready);
        menu.Items.Add(new Separator());
        Item("Налаштування", "", () => OpenPage("settings"));
        if (App.Current.Updater.State == UpdateState.Ready) Item("Перезапустити й оновити", "", App.Current.Updater.RestartNow);
        Item("Вийти", "", App.Current.ExitAll);
        if (IsPrivate) ThemeManager.Apply(menu.Resources, Palettes.Private, _services.Settings.Style);
        menu.IsOpen = true;
    }

    private void OpenPage(string page)
    {
        var url = AddressParser.InternalUrl(page);
        if (IsPrivate) { App.Current.OpenInNormalWindow([url]); return; }
        var existing = Tabs.FirstOrDefault(t => AddressParser.InternalPage(t.Url) == page);
        if (existing is not null) { Activate(existing); existing.Core?.Reload(); }
        else if (AddressParser.InternalPage(_active?.Url) == "newtab") Navigate(url);
        else AddTab(url, activate: true);
    }

    private void ShowNotice(string text, string action, Action onAction)
    {
        NoticeText.Text = text;
        NoticeAction.Content = action;
        _noticeAction = onAction;
        NoticeRow.Visibility = Visibility.Visible;
    }

    private void HideNotice() { NoticeRow.Visibility = Visibility.Collapsed; _noticeAction = null; }
    private void NoticeClose_Click(object sender, RoutedEventArgs e) => HideNotice();
    private void NoticeAction_Click(object sender, RoutedEventArgs e)
    {
        var action = _noticeAction;
        HideNotice();
        action?.Invoke();
    }

    // ---------- Клавіші ----------

    private void OnShortcut(object sender, KeyEventArgs e)
    {
        var key = e.Key == Key.System ? e.SystemKey : e.Key;
        Action? action = (Keyboard.Modifiers, key) switch
        {
            (ModifierKeys.Control, Key.T) => OpenNewTab,
            (ModifierKeys.Control, Key.W or Key.F4) => () => { if (_active is not null) CloseTab(_active); },
            (ModifierKeys.Control | ModifierKeys.Shift, Key.T) => ReopenClosedTab,
            (ModifierKeys.Control, Key.N) => () => App.Current.OpenWindow(false, []),
            (ModifierKeys.Control | ModifierKeys.Shift, Key.N) => () => App.Current.OpenWindow(true, []),
            (ModifierKeys.Control, Key.Tab or Key.PageDown) => () => SwitchBy(1),
            (ModifierKeys.Control | ModifierKeys.Shift, Key.Tab) or (ModifierKeys.Control, Key.PageUp) => () => SwitchBy(-1),
            (ModifierKeys.Control, >= Key.D1 and <= Key.D8) => () =>
            {
                var index = key - Key.D1;
                if (index < Tabs.Count) Activate(Tabs[index]);
            },
            (ModifierKeys.Control, Key.D9) => () => Activate(Tabs[^1]),
            (ModifierKeys.Control, Key.L) or (ModifierKeys.Alt, Key.D) or (ModifierKeys.None, Key.F6) => FocusAddress,
            (ModifierKeys.Control, Key.D) => ToggleBookmark,
            (ModifierKeys.Control, Key.H) => () => OpenPage("history"),
            (ModifierKeys.Control, Key.J) => () => OpenPage("downloads"),
            (ModifierKeys.Control | ModifierKeys.Shift, Key.O) => () => OpenPage("bookmarks"),
            (ModifierKeys.Control, Key.F) when _active?.Tools?.View.IsKeyboardFocusWithin != true => OpenFind,
            (ModifierKeys.Control, Key.P) => () => _active?.Core?.ShowPrintUI(),
            (ModifierKeys.Control, Key.S) => SavePage,
            (ModifierKeys.Control, Key.R) or (ModifierKeys.None, Key.F5) => () => _active?.Core?.Reload(),
            (ModifierKeys.Alt, Key.Left) => () => _active?.Core?.GoBack(),
            (ModifierKeys.Alt, Key.Right) => () => _active?.Core?.GoForward(),
            (ModifierKeys.Alt, Key.Home) => GoHome,
            (ModifierKeys.None, Key.F11) => ToggleFullScreen,
            (ModifierKeys.None, Key.F12) or (ModifierKeys.Control | ModifierKeys.Shift, Key.I) => ToggleTools,
            (ModifierKeys.Control | ModifierKeys.Shift, Key.J) => () => { if (_active is not null) OpenTools(_active, new { cmd = "show", panel = "console" }); },
            (ModifierKeys.Control | ModifierKeys.Shift, Key.C) => () => { if (_active is not null) OpenTools(_active, new { cmd = "pick" }); },
            (ModifierKeys.None, Key.Escape) when FindRow.Visibility == Visibility.Visible => () => CloseFind(focusPage: true),
            _ => null,
        };
        if (action is null) return;
        e.Handled = true;
        // Подія може йти з рушія, який чекає на відповідь; дію виконуємо після повернення керування.
        if (!e.IsRepeat || key is Key.Tab or Key.PageDown or Key.PageUp) Dispatcher.BeginInvoke(action);
    }

    // ---------- Вікно ----------

    private void Minimize_Click(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;
    private void Maximize_Click(object sender, RoutedEventArgs e) =>
        WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
    private void CloseWindow_Click(object sender, RoutedEventArgs e) => Close();

    public void BringToFront()
    {
        if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
        Activate();
    }

    private void UpdateFrame()
    {
        var maximized = WindowState == WindowState.Maximized;
        MaximizeBtn.Content = maximized ? "\uE923" : "\uE922";
        SetFrameMargin();
        // Остаточну рамку Windows застосовує вже після зміни стану, тому рахуємо ще раз.
        Dispatcher.BeginInvoke(DispatcherPriority.Background, SetFrameMargin);
    }

    private void SetFrameMargin()
    {
        if (IsClosing) return;
        // WindowChrome зсуває вміст за бічні рамки, а розгорнуте вікно ще й виходить за край екрана.
        Root.Margin = WindowBounds.Overflow(this, Root, WindowState == WindowState.Maximized && !_fullScreen);
    }

    private async void ToggleFullScreen()
    {
        SetFullScreen(!_fullScreen);
        if (!_fullScreen) { HideNotice(); return; }
        // Панелі сховано, тож підказуємо, як повернутися.
        Action exit = ToggleFullScreen;
        ShowNotice("Щоб вийти з повноекранного режиму, натисніть F11", "Вийти", exit);
        await Task.Delay(TimeSpan.FromSeconds(4));
        if (_noticeAction == exit) HideNotice();
    }

    private void SetFullScreen(bool on)
    {
        if (_fullScreen == on) return;
        if (on) _stateBeforeFullScreen = WindowState;
        _fullScreen = on;
        var chrome = on ? Visibility.Collapsed : Visibility.Visible;
        StripRow.Visibility = ToolRow.Visibility = HorizonRow.Visibility = chrome;
        RefreshBookmarks();

        WindowState = WindowState.Normal;
        WindowChrome.SetWindowChrome(this, on ? null : _chrome);
        WindowStyle = on ? WindowStyle.None : WindowStyle.SingleBorderWindow;
        ResizeMode = on ? ResizeMode.NoResize : ResizeMode.CanResize;
        WindowState = on ? WindowState.Maximized : _stateBeforeFullScreen;
        UpdateFrame();
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        base.OnClosing(e);
        if (e.Cancel) return;
        _sessionTimer.Stop();
        App.Current.WindowClosing(this);
        IsClosing = true;
        if (!IsPrivate && !_fullScreen)
        {
            var bounds = RestoreBounds;
            _services.Settings.WindowMaximized = WindowState == WindowState.Maximized;
            if (!bounds.IsEmpty)
            {
                _services.Settings.WindowWidth = bounds.Width;
                _services.Settings.WindowHeight = bounds.Height;
            }
            _services.MarkDirty("settings");
        }
        _services.SettingsChanged -= OnSettingsChanged;
        _services.BookmarksChanged -= RefreshBookmarks;
        foreach (var tab in Tabs) { tab.IsClosed = true; DisposeView(tab); }
        _services.Flush();
    }
}
