using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;
using Obriy.Core;

namespace Obriy;

// Власні інструменти розробника: відкриття, розташування, пункт контекстного меню.
public partial class MainWindow
{
    private void ToggleTools()
    {
        if (_active is not { } tab) return;
        if (tab.Tools is null) OpenTools(tab); else CloseTools(tab);
    }

    /// <summary>Відкриває інструменти або, якщо їх уже відкрито, лише передає команду.</summary>
    private async void OpenTools(BrowserTab tab, object? command = null)
    {
        if (tab.Core is not { } core) return;
        if (tab.Tools is { } opened)
        {
            if (command is not null) { opened.Command(command); opened.View.Focus(); }
            return;
        }

        var tools = new DevToolsPanel(core, () => new { look = Look(), dock = _services.Settings.ToolsDock });
        tab.Tools = tools;
        tools.CloseRequested += () => CloseTools(tab);
        tools.OpenRequested += url => AddTab(url, activate: true);
        tools.DockRequested += side =>
        {
            _services.Settings.ToolsDock = side == "right" ? "right" : "bottom";
            _services.MarkDirty("settings");
            ArrangeTools();
        };
        tools.FrameRequested += size =>
        {
            tab.Frame = size;
            // Масштаб сторінки спотворив би розміри екрана
            if (size is not null && tab.View is { } view) view.ZoomFactor = 1;
            ArrangeFrame(tab);
        };
        if (command is not null) tools.Command(command);
        ToolsHost.Children.Add(tools.View);
        ArrangeTools();
        try
        {
            await tools.StartAsync(IsPrivate);
            if (tab.Tools == tools && tab == _active) tools.View.Focus();
        }
        catch (Exception e)
        {
            if (tab.Tools != tools) return; // закрили, поки відкривалися
            _services.Log(e);
            CloseTools(tab);
            ShowNotice("Не вдалося відкрити інструменти розробника: " + e.Message, "Спробувати ще раз", () => OpenTools(tab));
        }
    }

    private void CloseTools(BrowserTab tab)
    {
        if (tab.Tools is not { } tools) return;
        tab.Tools = null;
        tab.Frame = null;
        ArrangeFrame(tab);
        ToolsHost.Children.Remove(tools.View);
        tools.Dispose();
        ArrangeTools();
        FocusPage(tab);
    }

    private void ArrangeTools()
    {
        var tools = _active?.Tools;
        if (_active is not null) ArrangeFrame(_active);
        foreach (UIElement view in ToolsHost.Children)
            view.Visibility = view == tools?.View ? Visibility.Visible : Visibility.Collapsed;

        var shown = tools is null ? Visibility.Collapsed : Visibility.Visible;
        ToolsHost.Visibility = ToolsSplitter.Visibility = shown;
        ContentGrid.RowDefinitions.Clear();
        ContentGrid.ColumnDefinitions.Clear();
        if (tools is null) return;

        var right = _services.Settings.ToolsDock == "right";
        var area = right ? ContentGrid.ActualWidth : ContentGrid.ActualHeight;
        var size = right ? _services.Settings.ToolsWidth : _services.Settings.ToolsHeight;
        if (area > 0) size = Math.Clamp(size, 140, Math.Max(140, area * .8));
        var length = new GridLength(size);
        if (right)
        {
            ContentGrid.ColumnDefinitions.Add(new ColumnDefinition { MinWidth = 120 });
            ContentGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            ContentGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = length, MinWidth = 140 });
        }
        else
        {
            ContentGrid.RowDefinitions.Add(new RowDefinition { MinHeight = 60 });
            ContentGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            ContentGrid.RowDefinitions.Add(new RowDefinition { Height = length, MinHeight = 100 });
        }
        Place(ToolsSplitter, 1);
        Place(ToolsHost, 2);
        ToolsSplitter.Width = right ? 5 : double.NaN;
        ToolsSplitter.Height = right ? double.NaN : 5;
        ToolsSplitter.ResizeDirection = right ? GridResizeDirection.Columns : GridResizeDirection.Rows;
        ToolsSplitter.HorizontalAlignment = HorizontalAlignment.Stretch;
        ToolsSplitter.VerticalAlignment = VerticalAlignment.Stretch;

        void Place(UIElement element, int index)
        {
            Grid.SetColumn(element, right ? index : 0);
            Grid.SetRow(element, right ? 0 : index);
        }
    }

    private void ViewHost_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Loaded, ArrangeFrames);
    }

    /// <summary>Екран пристрою стоїть посередині; якщо не вміщається, зменшується разом із вмістом.</summary>
    private void ArrangeFrame(BrowserTab tab)
    {
        if (tab.View is { } view)
        {
            var scale = 1.0;
            if (tab.Frame is { } size)
            {
                const double margin = 14;
                double width = PaneWidth(tab) - 2 * margin, height = ViewHost.ActualHeight - 2 * margin;
                scale = Math.Max(.05, Math.Min(1, Math.Min(width / size.Width, height / size.Height)));
                view.Width = Math.Round(size.Width * scale);
                view.Height = Math.Round(size.Height * scale);
                view.HorizontalAlignment = HorizontalAlignment.Center;
                view.VerticalAlignment = VerticalAlignment.Center;
                DeviceFrame.Width = view.Width + 14;
                DeviceFrame.Height = view.Height + 14;
                tab.Tools?.Command(new { cmd = "framed", scale });
            }
            else
            {
                view.Width = view.Height = double.NaN;
                view.HorizontalAlignment = HorizontalAlignment.Stretch;
                view.VerticalAlignment = VerticalAlignment.Stretch;
            }
        }
        DeviceFrame.Visibility = _active?.Frame is null ? Visibility.Collapsed : Visibility.Visible;
    }

    private void ToolsSplitter_DragCompleted(object sender, DragCompletedEventArgs e)
    {
        if (_services.Settings.ToolsDock == "right") _services.Settings.ToolsWidth = ToolsHost.ActualWidth;
        else _services.Settings.ToolsHeight = ToolsHost.ActualHeight;
        _services.MarkDirty("settings");
    }

    private void AddInspectItem(BrowserTab tab, CoreWebView2 core, CoreWebView2ContextMenuRequestedEventArgs e)
    {
        var environment = core.Environment;
        if (e.ContextMenuTarget.HasLinkUri && AddressParser.IsWeb(e.ContextMenuTarget.LinkUri))
        {
            var link = e.ContextMenuTarget.LinkUri;
            var beside = environment.CreateContextMenuItem("Відкрити посилання поруч", null, CoreWebView2ContextMenuItemKind.Command);
            beside.CustomItemSelected += (_, _) => Dispatcher.BeginInvoke(() => { if (tab != _active) Activate(tab); OpenBeside(link); });
            e.MenuItems.Insert(Math.Min(1, e.MenuItems.Count), beside);
        }
        var item = environment.CreateContextMenuItem("Дослідити елемент", null, CoreWebView2ContextMenuItemKind.Command);
        var dpi = System.Windows.Media.VisualTreeHelper.GetDpi(this);
        var zoom = tab.View?.ZoomFactor ?? 1;
        double x = e.Location.X / dpi.DpiScaleX / zoom, y = e.Location.Y / dpi.DpiScaleY / zoom;
        item.CustomItemSelected += (_, _) => Dispatcher.BeginInvoke(() => OpenTools(tab, new { cmd = "inspect", x, y }));
        if (e.MenuItems.Count > 0)
            e.MenuItems.Add(environment.CreateContextMenuItem("", null, CoreWebView2ContextMenuItemKind.Separator));
        e.MenuItems.Add(item);
    }
}
