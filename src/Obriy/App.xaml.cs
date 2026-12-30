using System.Diagnostics;
using System.Windows;
using Microsoft.Web.WebView2.Core;
using Microsoft.Win32;
using Obriy.Core;

namespace Obriy;

public partial class App : Application
{
    private SingleInstance? _instance;
    private bool _exiting, _windowsIsClosing;

    public BrowserServices Services { get; private set; } = null!;
    public Updater Updater { get; private set; } = null!;
    public AdBlocker Ads { get; private set; } = null!;
    public static new App Current => (App)Application.Current;
    public IEnumerable<MainWindow> BrowserWindows => Windows.OfType<MainWindow>().Where(w => !w.IsClosing);

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        if (e.Args is [Updater.ApplyArgument, ..])
        {
            Updater.Apply(e.Args);
            Shutdown();
            return;
        }
        var dataDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Obriy");
        var urls = new List<string>();
        bool isPrivate = false, restore = false;
        for (var i = 0; i < e.Args.Length; i++)
        {
            var arg = e.Args[i];
            if (arg == "--data-dir" && i + 1 < e.Args.Length) dataDir = Path.GetFullPath(e.Args[++i]);
            else if (arg == "--private") isPrivate = true;
            else if (arg == "--restore") restore = true; // перезапуск після оновлення
            else if (File.Exists(arg)) urls.Add(new Uri(Path.GetFullPath(arg)).AbsoluteUri);
            else if (AddressParser.IsNavigable(arg)) urls.Add(arg);
        }

        var request = new LaunchRequest([.. urls], isPrivate);
        _instance = new SingleInstance(dataDir);
        if (!_instance.IsFirst)
        {
            if (!_instance.Send(request))
                MessageBox.Show("Обрій уже запущено, але він не відповідає. Завершіть його в Диспетчері завдань і спробуйте ще раз.", "Обрій");
            Shutdown();
            return;
        }

        if (!EngineInstalled())
        {
            if (MessageBox.Show("Для роботи потрібен Microsoft Edge WebView2 Runtime. Відкрити сторінку завантаження?",
                    "Обрій", MessageBoxButton.YesNo) == MessageBoxResult.Yes)
                Process.Start(new ProcessStartInfo("https://developer.microsoft.com/microsoft-edge/webview2/") { UseShellExecute = true });
            Shutdown();
            return;
        }

        Services = new BrowserServices(dataDir);
        Ads = new AdBlocker(Services);
        DispatcherUnhandledException += (_, args) =>
        {
            Services.Log(args.Exception);
            args.Handled = true;
            MessageBox.Show("Сталася помилка: " + args.Exception.Message + "\n\nПодробиці записано у " +
                            Path.Combine(Services.DataDir, "errors.log"), "Обрій");
            if (Windows.Count == 0) Shutdown();
        };

        ApplyTheme();
        Services.SettingsChanged += ApplyTheme;
        SystemEvents.UserPreferenceChanged += OnUserPreferenceChanged;

        var session = Services.Settings.RestoreSession || restore ? Services.LoadSession() : [];
        if (isPrivate) OpenWindow(true, urls);
        else if (session.Count == 0) OpenWindow(false, urls);
        else
        {
            for (var i = 0; i < session.Count; i++)
                new MainWindow(Services, false, session[i], i == 0 ? urls : []).Show();
        }

        Updater = new Updater(Services);
        Updater.Changed += () => { foreach (var window in BrowserWindows) window.ShowUpdate(); };
        SessionEnding += (_, _) => _windowsIsClosing = true;
        _ = _instance.ListenAsync(r => Dispatcher.Invoke(() => HandleLaunch(r)));
    }

    private static bool EngineInstalled()
    {
        try { return !string.IsNullOrEmpty(CoreWebView2Environment.GetAvailableBrowserVersionString()); }
        catch (WebView2RuntimeNotFoundException) { return false; }
    }

    private void HandleLaunch(LaunchRequest request)
    {
        var urls = request.Urls.Where(AddressParser.IsNavigable).ToList();
        if (request.Private || urls.Count == 0) OpenWindow(request.Private, urls);
        else OpenInNormalWindow(urls);
    }

    public MainWindow OpenWindow(bool isPrivate, IReadOnlyList<string> urls)
    {
        var window = new MainWindow(Services, isPrivate, null, urls);
        window.Show();
        window.Activate();
        return window;
    }

    public void OpenInNormalWindow(IReadOnlyList<string> urls)
    {
        var window = BrowserWindows.LastOrDefault(w => !w.IsPrivate);
        if (window is null) { OpenWindow(false, urls); return; }
        foreach (var url in urls) window.AddTab(url, activate: true);
        window.BringToFront();
    }

    public void SaveSession(MainWindow? except = null)
    {
        if (_exiting) return;
        Services.SaveSession(BrowserWindows.Where(w => !w.IsPrivate && w != except).Select(w => w.Snapshot()));
    }

    /// <summary>Останнє звичайне вікно лишає по собі сеанс, решта закритих вікон — ні.</summary>
    public void WindowClosing(MainWindow window)
    {
        if (window.IsPrivate) return;
        if (BrowserWindows.Any(w => w != window && !w.IsPrivate)) SaveSession(window);
        else SaveSession();
    }

    public void ExitAll()
    {
        SaveSession();
        _exiting = true;
        foreach (var window in Windows.OfType<Window>().ToList()) window.Close();
    }

    private void ApplyTheme()
    {
        ThemeManager.Apply(Resources, ThemeManager.Current(Services.Settings), Services.Settings.Style);
        foreach (var window in BrowserWindows) window.UpdateLook();
    }

    private void OnUserPreferenceChanged(object sender, UserPreferenceChangedEventArgs e)
    {
        if (e.Category == UserPreferenceCategory.General) Dispatcher.BeginInvoke(ApplyTheme);
    }

    protected override void OnExit(ExitEventArgs e)
    {
        SystemEvents.UserPreferenceChanged -= OnUserPreferenceChanged;
        Services?.Flush();
        _instance?.Dispose();
        Updater?.InstallOnExit(_windowsIsClosing);
        base.OnExit(e);
    }
}
