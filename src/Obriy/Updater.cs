using System.Diagnostics;
using System.IO.Compression;
using System.Net;
using System.Net.Http;
using System.Text.Json;
using System.Windows.Threading;
using Obriy.Core;

namespace Obriy;

public enum UpdateState { Idle, Checking, Downloading, Ready, Latest, Failed }

/// <summary>
/// Автооновлення з випусків GitHub. Завантажує пакет у фоні, перевіряє контрольну суму,
/// а встановлює під час закриття браузера або одразу, якщо користувач погодився перезапустити.
/// Встановлену версію оновлює інсталятор, портативну — нова копія програми, що замінює файли старої.
/// </summary>
public sealed class Updater
{
    private static readonly HttpClient Http = CreateClient();
    private readonly BrowserServices _services;
    private readonly string _folder;
    private readonly Uri _feed;
    private readonly DispatcherTimer _timer;
    private UpdatePackage? _package;
    private bool _relaunch, _busy;

    public static Version Current { get; } = typeof(App).Assembly.GetName().Version!;
    public UpdateState State { get; private set; }
    public int Percent { get; private set; }
    public string Error { get; private set; } = "";
    public string? NewVersion => _package?.Version.ToString();
    public event Action? Changed;

    public Updater(BrowserServices services)
    {
        _services = services;
        _folder = Path.Combine(services.DataDir, "updates");
        // Для перевірки самого оновлення джерело можна підмінити, але лише на цьому комп'ютері
        _feed = Uri.TryCreate(Environment.GetEnvironmentVariable("OBRIY_UPDATE_FEED"), UriKind.Absolute, out var local) && local.IsLoopback
            ? local : new Uri(UpdateFeed.Latest);
        _timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(10) };
        _timer.Tick += (_, _) =>
        {
            _timer.Interval = TimeSpan.FromHours(6);
            if (_services.Settings.AutoUpdate) _ = CheckAsync();
        };
        _timer.Start();
    }

    private static HttpClient CreateClient()
    {
        var client = new HttpClient { Timeout = TimeSpan.FromMinutes(20) };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("Obriy/" + Current.ToString(3));
        return client;
    }

    private static bool IsInstalled => File.Exists(Path.Combine(AppContext.BaseDirectory, "unins000.exe"));

    private void Set(UpdateState state, string error = "")
    {
        State = state;
        Error = error;
        Changed?.Invoke();
    }

    public async Task CheckAsync()
    {
        if (_busy || State == UpdateState.Ready) return;
        _busy = true;
        Percent = 0;
        try
        {
            Set(UpdateState.Checking);
            using var response = await Http.GetAsync(_feed);
            if (response.StatusCode == HttpStatusCode.NotFound)
            {
                Set(UpdateState.Failed, "Сторінка випусків недоступна.");
                return;
            }
            response.EnsureSuccessStatusCode();
            _package = UpdateFeed.Parse(await response.Content.ReadAsStringAsync(), _feed, Current, IsInstalled);
            if (_package is null)
            {
                Clean();
                Set(UpdateState.Latest);
                return;
            }
            var path = Path.Combine(_folder, _package.FileName);
            if (!await Task.Run(() => UpdateFeed.Matches(path, _package)))
            {
                Clean();
                Set(UpdateState.Downloading);
                await DownloadAsync(_package, path);
            }
            Set(UpdateState.Ready);
        }
        catch (Exception e) when (e is HttpRequestException or IOException or UnauthorizedAccessException or TaskCanceledException
                                      or JsonException or FormatException or KeyNotFoundException or InvalidOperationException)
        {
            // Немає мережі — звична річ, у журнал пишемо лише справжні збої
            if (e is not (HttpRequestException or TaskCanceledException)) _services.Log(e);
            Set(UpdateState.Failed, e is HttpRequestException or TaskCanceledException ? "Немає зв'язку із сервером оновлень." : e.Message);
        }
        finally { _busy = false; }
    }

    private async Task DownloadAsync(UpdatePackage package, string path)
    {
        Directory.CreateDirectory(_folder);
        var part = path + ".part";
        using (var response = await Http.GetAsync(package.Url, HttpCompletionOption.ResponseHeadersRead))
        {
            response.EnsureSuccessStatusCode();
            await using var input = await response.Content.ReadAsStreamAsync();
            await using var output = File.Create(part);
            var buffer = new byte[1 << 17];
            long received = 0;
            for (int read; (read = await input.ReadAsync(buffer)) > 0;)
            {
                received += read;
                if (received > package.Size) throw new IOException("Файл оновлення більший, ніж заявлено.");
                await output.WriteAsync(buffer.AsMemory(0, read));
                var percent = (int)(received * 100 / package.Size);
                if (percent == Percent) continue;
                Percent = percent;
                Changed?.Invoke();
            }
        }
        if (!await Task.Run(() => UpdateFeed.Matches(part, package)))
        {
            File.Delete(part);
            throw new IOException("Контрольна сума оновлення не збіглася, файл видалено.");
        }
        File.Move(part, path, overwrite: true);
    }

    /// <summary>Прибирає старі пакети. Папку веде лише цей клас.</summary>
    private void Clean()
    {
        try { if (Directory.Exists(_folder)) Directory.Delete(_folder, true); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { } // ще зайнята — приберемо наступного разу
    }

    public void RestartNow()
    {
        if (State != UpdateState.Ready) return;
        _relaunch = true;
        App.Current.ExitAll();
    }

    /// <summary>Викликається останнім, коли вікна закрито й дані збережено.</summary>
    public void InstallOnExit(bool windowsIsClosing)
    {
        _timer.Stop();
        if (State != UpdateState.Ready || _package is null || windowsIsClosing || !(_relaunch || _services.Settings.AutoUpdate)) return;
        try
        {
            var path = Path.Combine(_folder, _package.FileName);
            if (!UpdateFeed.Matches(path, _package)) return; // файл змінився після завантаження
            if (IsInstalled) RunSetup(path); else RunCopy(path);
        }
        catch (Exception e) { _services.Log(e); }
    }

    private void RunSetup(string path)
    {
        var start = new ProcessStartInfo(path);
        foreach (var arg in new[] { "/VERYSILENT", "/SUPPRESSMSGBOXES", "/NORESTART", "/DIR=" + AppContext.BaseDirectory.TrimEnd('\\'),
                     "/LOG=" + Path.Combine(_services.DataDir, "update.log"), "/RELAUNCH=" + (_relaunch ? "1" : "0"), "/PROFILE=" + _services.DataDir })
            start.ArgumentList.Add(arg);
        Process.Start(start)?.Dispose();
    }

    private void RunCopy(string path)
    {
        var stage = Path.Combine(_folder, "new");
        if (Directory.Exists(stage)) Directory.Delete(stage, true);
        ZipFile.ExtractToDirectory(path, stage);
        var start = new ProcessStartInfo(Path.Combine(stage, "Obriy.exe"));
        foreach (var arg in new[] { ApplyArgument, AppContext.BaseDirectory, Environment.ProcessId.ToString(), _services.DataDir, _relaunch ? "1" : "0" })
            start.ArgumentList.Add(arg);
        Process.Start(start)?.Dispose();
    }

    public const string ApplyArgument = "--apply-update";

    /// <summary>Нова копія програми, запущена з тимчасової папки: чекає на закриття старої та замінює її файли.</summary>
    public static void Apply(string[] args)
    {
        if (args is not [_, var target, var pid, var dataDir, var relaunch]) return;
        try
        {
            try
            {
                using var old = Process.GetProcessById(int.Parse(pid));
                old.WaitForExit(30000);
            }
            catch (ArgumentException) { } // уже закрився
            var backup = Path.Combine(dataDir, "updates", "old");
            for (var attempt = 1; ; attempt++)
            {
                try { FolderUpdate.Apply(AppContext.BaseDirectory, target, backup); break; }
                catch (IOException) when (attempt < 5) { Thread.Sleep(2000); } // файли може ще тримати антивірус
            }
        }
        catch (Exception e)
        {
            try { File.AppendAllText(Path.Combine(dataDir, "errors.log"), $"{DateTimeOffset.Now:u} {e}\n\n"); }
            catch (IOException) { }
        }
        if (relaunch != "1") return;
        var start = new ProcessStartInfo(Path.Combine(target, "Obriy.exe")) { WorkingDirectory = target };
        foreach (var arg in new[] { "--restore", "--data-dir", dataDir }) start.ArgumentList.Add(arg);
        Process.Start(start)?.Dispose();
    }
}
