using System.Net.Http;
using System.Windows.Threading;
using Obriy.Core;

namespace Obriy;

/// <summary>Завантажує відкриті списки фільтрів, оновлює їх кожні кілька днів і тримає розібраними в пам'яті.</summary>
public sealed class AdBlocker
{
    private static readonly (string File, string Url)[] Lists =
    [
        ("easylist.txt", "https://easylist.to/easylist/easylist.txt"),
        ("ukrainian.txt", "https://filters.adtidy.org/extension/ublock/filters/23.txt"), // AdGuard Ukrainian
    ];
    private static readonly TimeSpan Fresh = TimeSpan.FromDays(4);

    private readonly BrowserServices _services;
    private readonly string _folder;
    private bool _busy;

    /// <summary>null, доки списки не готові або блокування вимкнено.</summary>
    public AdFilter? Filter { get; private set; }
    public string Problem { get; private set; } = "";
    public DateTime? Updated { get; private set; }
    public event Action? Changed;

    public AdBlocker(BrowserServices services)
    {
        _services = services;
        _folder = Path.Combine(services.DataDir, "filters");
        var timer = new DispatcherTimer { Interval = TimeSpan.FromHours(6) };
        timer.Tick += (_, _) => _ = RefreshAsync();
        timer.Start();
        services.SettingsChanged += () => { if (services.Settings.BlockAds != Filter is not null) _ = RefreshAsync(); };
        _ = RefreshAsync();
    }

    private async Task RefreshAsync()
    {
        if (_busy) return;
        _busy = true;
        try
        {
            if (!_services.Settings.BlockAds) { Filter = null; return; }
            if (Filter is null) await LoadAsync(); // спершу те, що вже є: працює й без мережі
            var changed = false;
            foreach (var (file, url) in Lists) changed |= await DownloadAsync(Path.Combine(_folder, file), url);
            if (changed) await LoadAsync();
        }
        catch (Exception e) { _services.Log(e); Problem = e.Message; }
        finally { _busy = false; Changed?.Invoke(); }
    }

    private async Task LoadAsync()
    {
        var paths = Lists.Select(l => Path.Combine(_folder, l.File)).Where(File.Exists).ToList();
        if (paths.Count == 0) return;
        Filter = await Task.Run(() => AdFilter.Parse(paths.SelectMany(File.ReadLines)));
        Updated = paths.Min(File.GetLastWriteTime);
    }

    private async Task<bool> DownloadAsync(string path, string url)
    {
        if (File.Exists(path) && DateTime.Now - File.GetLastWriteTime(path) < Fresh) return false;
        try
        {
            using var http = new HttpClient { Timeout = TimeSpan.FromMinutes(2), MaxResponseContentBufferSize = 30_000_000 };
            http.DefaultRequestHeaders.UserAgent.ParseAdd("Obriy/" + Updater.Current.ToString(3));
            var text = await http.GetStringAsync(url);
            // Замість списку може прийти сторінка помилки чи вхід у мережу готелю
            if (text.Length < 10_000 || !text.TrimStart('\uFEFF').StartsWith('[') && !text.StartsWith('!')) throw new IOException("Замість списку фільтрів прийшло щось інше.");
            Directory.CreateDirectory(_folder);
            await File.WriteAllTextAsync(path + ".tmp", text);
            File.Move(path + ".tmp", path, overwrite: true);
            Problem = "";
            return true;
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException or IOException)
        {
            Problem = "Не вдалося завантажити списки фільтрів. Наступна спроба — за кілька годин або після перезапуску.";
            return false;
        }
    }
}
