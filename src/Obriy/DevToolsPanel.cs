using System.Runtime.InteropServices;
using System.Text.Json;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;
using Obriy.Core;

namespace Obriy;

/// <summary>
/// Власні інструменти розробника однієї вкладки. Інтерфейс — сторінка devtools.html в окремому WebView,
/// а цей клас передає її команди рушію вкладки протоколом Chromium DevTools і повертає події.
/// </summary>
public sealed class DevToolsPanel : IDisposable
{
    // Окремий сайт — отже, й окремий процес: налагоджувач, зупиняючи сторінку, не зупинить самі інструменти.
    private const string Host = "obriy-tools.example";
    private const string PageUrl = "https://" + Host + "/devtools.html";

    private static readonly string[] Events =
    [
        "Runtime.consoleAPICalled", "Runtime.exceptionThrown", "Runtime.executionContextsCleared", "Log.entryAdded",
        "DOM.documentUpdated", "DOM.setChildNodes", "DOM.childNodeInserted", "DOM.childNodeRemoved", "DOM.childNodeCountUpdated",
        "DOM.attributeModified", "DOM.attributeRemoved", "DOM.characterDataModified",
        "CSS.styleSheetAdded", "CSS.styleSheetRemoved", "Overlay.inspectNodeRequested", "Overlay.inspectModeCanceled",
        "Network.requestWillBeSent", "Network.responseReceived", "Network.loadingFinished", "Network.loadingFailed",
        "Page.frameNavigated", "Page.domContentEventFired", "Page.loadEventFired",
        "Debugger.scriptParsed", "Debugger.paused", "Debugger.resumed",
    ];

    // Порядок важливий: Overlay і CSS залежать від DOM.
    private static readonly (string Method, string Parameters)[] Cleanup =
    [
        ("Debugger.disable", "{}"), ("Overlay.disable", "{}"), ("CSS.disable", "{}"), ("DOM.disable", "{}"),
        ("Network.setCacheDisabled", "{\"cacheDisabled\":false}"), ("Network.disable", "{}"), ("Log.disable", "{}"), ("Runtime.disable", "{}"),
        ("Emulation.clearDeviceMetricsOverride", "{}"), ("Emulation.setTouchEmulationEnabled", "{\"enabled\":false}"),
        ("Emulation.setEmitTouchEventsForMouse", "{\"enabled\":false}"), ("Emulation.setUserAgentOverride", "{\"userAgent\":\"\"}"),
        ("Emulation.setEmulatedMedia", "{\"features\":[]}"), ("Emulation.setEmulatedVisionDeficiency", "{\"type\":\"none\"}"),
        ("Page.disable", "{}"),
    ];

    private readonly CoreWebView2 _target;
    private readonly Func<object> _state;
    private readonly List<(CoreWebView2DevToolsProtocolEventReceiver Receiver,
        EventHandler<CoreWebView2DevToolsProtocolEventReceivedEventArgs> Handler)> _receivers = [];
    private readonly Queue<object> _waiting = new();
    private CoreWebView2? _core;
    private bool _ready, _disposed;

    public WebView2 View { get; } = new();

    public event Action? CloseRequested;
    public event Action<string>? DockRequested;
    public event Action<string>? OpenRequested;
    /// <summary>Показати сторінку у вікні заданого розміру (у CSS-пікселях); null — на все місце.</summary>
    public event Action<System.Windows.Size?>? FrameRequested;

    public DevToolsPanel(CoreWebView2 target, Func<object> state)
    {
        _target = target;
        _state = state;
    }

    public async Task StartAsync(bool isPrivate)
    {
        var environment = _target.Environment;
        var options = environment.CreateCoreWebView2ControllerOptions();
        options.IsInPrivateModeEnabled = isPrivate;
        await View.EnsureCoreWebView2Async(environment, options);
        if (_disposed) return;

        var core = _core = View.CoreWebView2;
        core.Settings.AreDevToolsEnabled = false;
        core.Settings.AreHostObjectsAllowed = false;
        core.Settings.AreBrowserAcceleratorKeysEnabled = false;
        core.Settings.IsStatusBarEnabled = false;
        core.Settings.IsZoomControlEnabled = false;
        core.SetVirtualHostNameToFolderMapping(Host, Path.Combine(AppContext.BaseDirectory, "pages"),
            CoreWebView2HostResourceAccessKind.DenyCors);
        // Сторінка інструментів має доступ до рушія, тому нічого іншого в цьому WebView не відкривається.
        core.NavigationStarting += (_, e) => { if (e.Uri != PageUrl) e.Cancel = true; };
        core.NewWindowRequested += (_, e) =>
        {
            e.Handled = true;
            if (AddressParser.IsWeb(e.Uri)) OpenRequested?.Invoke(e.Uri);
        };
        core.ProcessFailed += (_, _) => View.Dispatcher.BeginInvoke(() => CloseRequested?.Invoke());
        core.WebMessageReceived += OnMessage;

        foreach (var name in Events)
        {
            var receiver = _target.GetDevToolsProtocolEventReceiver(name);
            void Handler(object? sender, CoreWebView2DevToolsProtocolEventReceivedEventArgs e) =>
                Post($"{{\"event\":\"{name}\",\"params\":{e.ParameterObjectAsJson}}}");
            receiver.DevToolsProtocolEventReceived += Handler;
            _receivers.Add((receiver, Handler));
        }
        core.Navigate(PageUrl);
    }

    /// <summary>Команда інтерфейсу інструментів; до його готовності чекає в черзі.</summary>
    public void Command(object command)
    {
        if (_ready) Post(JsonSerializer.Serialize(command, JsonFile.Options));
        else _waiting.Enqueue(command);
    }

    private void Post(string json)
    {
        if (_disposed || _core is null) return;
        try { _core.PostWebMessageAsJson(json); }
        catch (Exception e) when (e is InvalidOperationException or COMException) { } // панель саме закривається
    }

    private async void OnMessage(object? sender, CoreWebView2WebMessageReceivedEventArgs e)
    {
        if (e.Source != PageUrl) return;
        using var message = JsonDocument.Parse(e.WebMessageAsJson);
        var root = message.RootElement;
        string Text(string name) => root.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString()! : "";

        switch (Text("cmd"))
        {
            case "ready":
                _ready = true;
                Command(_state());
                while (_waiting.TryDequeue(out var command)) Command(command);
                break;
            case "close": CloseRequested?.Invoke(); break;
            case "dock": DockRequested?.Invoke(Text("side")); break;
            case "open" when AddressParser.IsWeb(Text("url")): OpenRequested?.Invoke(Text("url")); break;
            case "frame":
                double width = root.GetProperty("width").GetDouble(), height = root.GetProperty("height").GetDouble();
                FrameRequested?.Invoke(width >= 50 && height >= 50 && width <= 7680 && height <= 7680 ? new System.Windows.Size(width, height) : null);
                break;
            case "cdp":
                var id = root.GetProperty("id").GetInt32();
                var parameters = root.TryGetProperty("params", out var p) ? p.GetRawText() : "{}";
                try
                {
                    var result = await _target.CallDevToolsProtocolMethodAsync(Text("method"), parameters);
                    Post($"{{\"id\":{id},\"result\":{(string.IsNullOrEmpty(result) ? "{}" : result)}}}");
                }
                catch (Exception error)
                {
                    Post(JsonSerializer.Serialize(new { id, error = error.Message }, JsonFile.Options));
                }
                break;
        }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        foreach (var (receiver, handler) in _receivers)
        {
            try { receiver.DevToolsProtocolEventReceived -= handler; }
            catch (Exception e) when (e is InvalidOperationException or COMException) { } // вкладку вже закрито
        }
        foreach (var (method, parameters) in Cleanup) _ = QuietAsync(method, parameters);
        View.Dispose();
    }

    private async Task QuietAsync(string method, string parameters)
    {
        try { await _target.CallDevToolsProtocolMethodAsync(method, parameters); }
        catch (Exception) { } // вкладка могла закритися раніше за інструменти
    }
}
