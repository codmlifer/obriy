using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Windows.Media;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;

namespace Obriy;

/// <summary>Стан однієї вкладки. WebView створюється лише тоді, коли вкладку вперше відкривають.</summary>
public sealed class BrowserTab : INotifyPropertyChanged
{
    private string _title = "Нова вкладка";
    private string _url = "";
    private ImageSource? _icon;
    private bool _isActive, _isLoading, _isAudible, _isMuted, _isBeside;

    public string Title { get => _title; set => Set(ref _title, value); }
    public string Url { get => _url; set => Set(ref _url, value); }
    public ImageSource? Icon
    {
        get => _icon;
        set
        {
            Set(ref _icon, value);
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(HasIcon)));
        }
    }
    public bool HasIcon => _icon is not null;
    public bool IsActive { get => _isActive; set => Set(ref _isActive, value); }
    public bool IsLoading { get => _isLoading; set => Set(ref _isLoading, value); }
    public bool IsAudible { get => _isAudible; set => Set(ref _isAudible, value); }
    public bool IsMuted { get => _isMuted; set => Set(ref _isMuted, value); }

    /// <summary>Вкладка, показана поруч з активною.</summary>
    public bool IsBeside { get => _isBeside; set => Set(ref _isBeside, value); }
    public BrowserTab? Partner { get; set; }

    /// <summary>Хост сторінки, що завантажується або відкрита: від нього залежить, які запити вважати рекламою.</summary>
    public string PageHost { get; set; } = "";
    public bool AdsAllowed { get; set; }
    public int Blocked { get; set; }
    /// <summary>Класи й ідентифікатори сторінки, для яких правила вже застосовано.</summary>
    public HashSet<string> SeenNames { get; } = [];

    /// <summary>Стаття для режиму читання (JSON) та адреса, з якої її взято.</summary>
    public string? Article { get; set; }
    public string ArticleUrl { get; set; } = "";

    /// <summary>Адреса, яку треба відкрити, щойно WebView буде готовий.</summary>
    public string? PendingUrl { get; set; }
    public bool HasCertificateError { get; set; }
    public bool IsClosed { get; set; }
    public WebView2? View { get; set; }
    public Task? InitTask { get; set; }

    /// <summary>Рушій вкладки; null, доки він не готовий.</summary>
    public CoreWebView2? Core { get; set; }

    /// <summary>Інструменти розробника, якщо їх відкрито для цієї вкладки.</summary>
    public DevToolsPanel? Tools { get; set; }

    /// <summary>Розмір екрана, який емулюють інструменти розробника; null — сторінка займає все місце.</summary>
    public System.Windows.Size? Frame { get; set; }

    public event PropertyChangedEventHandler? PropertyChanged;

    private void Set<T>(ref T field, T value, [CallerMemberName] string? name = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value)) return;
        field = value;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
    }
}
