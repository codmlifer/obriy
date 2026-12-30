using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Threading;
using Obriy.Core;

namespace Obriy;

// Дві сторінки поруч: вкладки, з'єднані в пару, видно одночасно; активна — та, у якій працюють.
public partial class MainWindow
{
    /// <summary>Друга сторінка пари. Відео на весь екран показуємо саме.</summary>
    private BrowserTab? Beside => _active?.Core?.ContainsFullScreenElement == true ? null : _active?.Partner;

    private void Pair(BrowserTab first, BrowserTab second)
    {
        if (first == second) return;
        Unpair(first);
        Unpair(second);
        first.Partner = second;
        second.Partner = first;
        _ = EnsureViewAsync(second);
        ArrangeViews();
        SessionChanged();
    }

    private void Unpair(BrowserTab tab)
    {
        if (tab.Partner is not { } partner) return;
        tab.Partner = partner.Partner = null;
        ArrangeViews();
        SessionChanged();
    }

    /// <summary>Відкриває адресу поруч: у вже наявній другій половині або в новій вкладці.</summary>
    private void OpenBeside(string url)
    {
        if (_active is not { } tab || !AddressParser.IsNavigable(url)) return;
        if (tab.Partner is { Core: { } core }) { core.Navigate(url); return; }
        Pair(tab, AddTab(url, activate: false, index: Tabs.IndexOf(tab) + 1));
    }

    private void ToggleSplit()
    {
        if (_active is not { } tab) return;
        if (tab.Partner is not null) { Unpair(tab); return; }
        var other = AddTab(AddressParser.InternalUrl("newtab"), activate: false, index: Tabs.IndexOf(tab) + 1);
        Pair(tab, other);
        Activate(other);
        FocusAddress();
    }

    private void Tab_RightUp(object sender, MouseButtonEventArgs e)
    {
        e.Handled = true;
        var tab = (BrowserTab)((FrameworkElement)sender).DataContext;
        var menu = new ContextMenu();
        if (tab.Partner is not null) menu.Items.Add(Item("Залишити одну сторінку", () => Unpair(tab)));
        else if (tab == _active) menu.Items.Add(Item("Відкрити поруч нову вкладку", ToggleSplit));
        else menu.Items.Add(Item("Показати поруч з поточною", () => { if (_active is not null) Pair(_active, tab); }));
        menu.Items.Add(Item("Закрити вкладку", () => CloseTab(tab)));
        menu.PlacementTarget = (UIElement)sender;
        ShowMenu(menu, null);
    }

    /// <summary>Розставляє сторінки. Неактивні сховані; ще не готові тримаємо за межами екрана: схований WebView не ініціалізується.</summary>
    private void ArrangeViews()
    {
        var partner = Beside;
        if (partner is not null != ViewHost.ColumnDefinitions.Count > 0)
        {
            ViewHost.ColumnDefinitions.Clear();
            if (partner is not null)
            {
                ViewHost.ColumnDefinitions.Add(new ColumnDefinition { MinWidth = 160, Width = new GridLength(_splitRatio, GridUnitType.Star) });
                ViewHost.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                ViewHost.ColumnDefinitions.Add(new ColumnDefinition { MinWidth = 160, Width = new GridLength(1 - _splitRatio, GridUnitType.Star) });
            }
        }
        // Ліворуч та, чия вкладка стоїть раніше
        var activeRight = partner is not null && Tabs.IndexOf(partner) < Tabs.IndexOf(_active!);
        var activeColumn = activeRight ? 2 : 0;
        foreach (var tab in Tabs)
        {
            tab.IsBeside = tab == partner;
            if (tab.View is not { } view) continue;
            var shown = tab == _active || tab == partner;
            var top = partner is null || !shown ? 0 : 3; // місце для лінії, що позначає активну половину
            Grid.SetColumn(view, tab == partner ? 2 - activeColumn : shown ? activeColumn : 0);
            view.Margin = shown || tab.Core is not null ? new Thickness(0, top, 0, 0) : new Thickness(-20000, 0, 20000, 0);
            view.Visibility = shown || tab.Core is null ? Visibility.Visible : Visibility.Collapsed;
        }
        var split = partner is null ? Visibility.Collapsed : Visibility.Visible;
        SplitLine.Visibility = PaneMark.Visibility = split;
        Grid.SetColumn(SplitLine, partner is null ? 0 : 1);
        Grid.SetColumn(PaneMark, activeColumn);
        Grid.SetColumn(DeviceFrame, activeColumn);
        // Ширина половин стане відомою після розкладання
        Dispatcher.BeginInvoke(DispatcherPriority.Loaded, ArrangeFrames);
    }

    private double _splitRatio = .5;

    private void SplitLine_DragDelta(object sender, DragDeltaEventArgs e) => Dispatcher.BeginInvoke(DispatcherPriority.Loaded, ArrangeFrames);

    private void SplitLine_DragCompleted(object sender, DragCompletedEventArgs e)
    {
        if (ViewHost.ColumnDefinitions.Count != 3) return;
        double left = ViewHost.ColumnDefinitions[0].ActualWidth, right = ViewHost.ColumnDefinitions[2].ActualWidth;
        if (left + right > 0) _splitRatio = left / (left + right);
    }

    private double PaneWidth(BrowserTab tab) => ViewHost.ColumnDefinitions.Count == 3 && tab.View is { } view
        ? ViewHost.ColumnDefinitions[Grid.GetColumn(view)].ActualWidth : ViewHost.ActualWidth;

    private void ArrangeFrames()
    {
        if (IsClosing) return;
        foreach (var tab in Tabs) if (tab.Frame is not null && (tab == _active || tab == Beside)) ArrangeFrame(tab);
    }
}
