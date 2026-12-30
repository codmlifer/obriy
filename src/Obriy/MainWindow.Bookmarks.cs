using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using Obriy.Core;

namespace Obriy;

// Панель закладок, папки й меню зірочки.
public partial class MainWindow
{
    /// <summary>Підкреслення в назві WPF вважає позначкою клавіші, тому подвоюємо.</summary>
    private static string MenuText(string text) => (text.Length > 60 ? text[..60] + "…" : text).Replace("_", "__");

    private static MenuItem Item(string text, Action action, bool enabled = true)
    {
        var item = new MenuItem { Header = MenuText(text), IsEnabled = enabled };
        item.Click += (_, e) => { e.Handled = true; action(); };
        return item;
    }

    private void ShowMenu(ContextMenu menu, UIElement? target)
    {
        if (IsPrivate) ThemeManager.Apply(menu.Resources, Palettes.Private, _services.Settings.Style);
        if (target is not null) { menu.PlacementTarget = target; menu.Placement = PlacementMode.Bottom; }
        menu.IsOpen = true;
    }

    private void RefreshBookmarks()
    {
        var bar = _services.Bookmarks.Children(null).ToList();
        BookmarkItems.ItemsSource = bar;
        BookmarksRow.Visibility = !_fullScreen && _services.Settings.ShowBookmarksBar && bar.Count > 0
            ? Visibility.Visible : Visibility.Collapsed;
        UpdateStar();
    }

    /// <summary>Нова сторінка одразу потрапляє в останню вибрану папку; меню дає змінити папку чи видалити закладку.</summary>
    private void BookmarkPage()
    {
        if (_active is not { } tab || !AddressParser.IsWeb(tab.Url)) return;
        var store = _services.Bookmarks;
        var isNew = !store.Contains(tab.Url);
        if (isNew)
        {
            store.Add(tab.Url, tab.Title, DateTimeOffset.Now, _services.LastBookmarkFolder);
            _services.NotifyBookmarks();
        }
        var bookmark = store.Find(tab.Url)!;
        var menu = new ContextMenu();
        menu.Items.Add(new MenuItem { Header = isNew ? "Закладку додано. Папка:" : "Папка закладки:", IsEnabled = false });
        void Folder(string title, Guid? id, int depth)
        {
            var item = Item(title, () =>
            {
                store.Move(bookmark.Id, id);
                _services.LastBookmarkFolder = id;
                _services.NotifyBookmarks();
            });
            item.IsChecked = bookmark.Parent == id;
            item.Header = new TextBlock { Text = title.Length > 60 ? title[..60] + "…" : title, Margin = new Thickness(depth * 14, 0, 0, 0) };
            System.Windows.Automation.AutomationProperties.SetName(item, title);
            menu.Items.Add(item);
        }
        Folder("Панель закладок", null, 0);
        foreach (var (folder, depth) in store.Folders()) Folder(folder.Title, folder.Id, depth + 1);
        menu.Items.Add(new Separator());
        menu.Items.Add(Item("Папки та впорядкування", () => OpenPage("bookmarks")));
        menu.Items.Add(Item("Видалити закладку", () => { store.Delete(bookmark.Id); _services.NotifyBookmarks(); }));
        ShowMenu(menu, StarBtn);
    }

    private static Bookmark BookmarkOf(object sender) => (Bookmark)((FrameworkElement)sender).DataContext;

    private void OpenBookmark(Bookmark bookmark, bool newTab)
    {
        if (!AddressParser.IsNavigable(bookmark.Url)) return;
        if (newTab) AddTab(bookmark.Url, activate: false);
        else Navigate(bookmark.Url);
    }

    private void FillFolder(ItemsControl menu, Bookmark folder)
    {
        menu.Items.Clear();
        var children = _services.Bookmarks.Children(folder.Id).ToList();
        if (children.Count == 0) menu.Items.Add(new MenuItem { Header = "Папка порожня", IsEnabled = false });
        foreach (var child in children)
        {
            if (!child.IsFolder)
            {
                var link = Item(child.Title, () => OpenBookmark(child, Keyboard.Modifiers.HasFlag(ModifierKeys.Control)));
                link.ToolTip = child.Url;
                menu.Items.Add(link);
                continue;
            }
            var inner = new MenuItem { Header = MenuText(child.Title) };
            inner.Items.Add(new MenuItem()); // щоб з'явилася стрілка; вміст — під час відкриття
            inner.SubmenuOpened += (sender, e) => { if (e.OriginalSource == sender) FillFolder(inner, child); };
            menu.Items.Add(inner);
        }
    }

    private void OpenAll(Bookmark folder)
    {
        foreach (var child in _services.Bookmarks.Children(folder.Id).Where(b => !b.IsFolder).Take(30).ToList()) OpenBookmark(child, true);
    }

    private void Star_Click(object sender, RoutedEventArgs e) => BookmarkPage();

    private void Bookmark_Click(object sender, RoutedEventArgs e)
    {
        var bookmark = BookmarkOf(sender);
        if (!bookmark.IsFolder) { OpenBookmark(bookmark, Keyboard.Modifiers.HasFlag(ModifierKeys.Control)); return; }
        var menu = new ContextMenu();
        FillFolder(menu, bookmark);
        ShowMenu(menu, (UIElement)sender);
    }

    private void Bookmark_MouseDown(object sender, MouseButtonEventArgs e)
    {
        var bookmark = BookmarkOf(sender);
        if (e.ChangedButton == MouseButton.Middle) { if (bookmark.IsFolder) OpenAll(bookmark); else OpenBookmark(bookmark, true); }
    }

    private void Bookmark_RightUp(object sender, MouseButtonEventArgs e)
    {
        e.Handled = true;
        var bookmark = BookmarkOf(sender);
        var menu = new ContextMenu();
        if (bookmark.IsFolder)
        {
            var count = _services.Bookmarks.Children(bookmark.Id).Count(b => !b.IsFolder);
            menu.Items.Add(Item($"Відкрити всі закладки ({Math.Min(count, 30)})", () => OpenAll(bookmark), count > 0));
            menu.Items.Add(Item("Папки та впорядкування", () => OpenPage("bookmarks")));
        }
        else
        {
            menu.Items.Add(Item("Відкрити в новій вкладці", () => OpenBookmark(bookmark, true)));
            menu.Items.Add(Item("Відкрити поруч", () => OpenBeside(bookmark.Url)));
            menu.Items.Add(Item("Видалити закладку", () => { _services.Bookmarks.Delete(bookmark.Id); _services.NotifyBookmarks(); }));
        }
        ShowMenu(menu, (UIElement)sender);
    }

    private void Bookmarks_Wheel(object sender, MouseWheelEventArgs e)
    {
        var scroll = (ScrollViewer)sender;
        scroll.ScrollToHorizontalOffset(scroll.HorizontalOffset - e.Delta);
        e.Handled = true;
    }
}
