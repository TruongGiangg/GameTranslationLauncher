using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace GameTranslationLauncher.Wpf.Controls;

/// <summary>
/// Phím tắt cho thanh danh sách game: Ctrl+F vào ô tìm, Esc xóa tìm kiếm, ↓/Enter từ ô tìm chuyển sang danh sách.
/// Danh sách luôn cuộn tới game đang chọn (khi mở lại Launcher hoặc khi đổi lựa chọn bằng bàn phím).
/// Home/End/PageUp/PageDown và gõ chữ để nhảy tới game là hành vi sẵn có của ListBox.
/// </summary>
public static class GameListKeyboard
{
    /// <summary>Gắn vào ô tìm; giá trị là ListBox danh sách game.</summary>
    public static readonly DependencyProperty ListProperty = DependencyProperty.RegisterAttached(
        "List", typeof(ListBox), typeof(GameListKeyboard), new PropertyMetadata(null, OnListChanged));

    public static ListBox? GetList(DependencyObject element) => (ListBox?)element.GetValue(ListProperty);

    public static void SetList(DependencyObject element, ListBox? value) => element.SetValue(ListProperty, value);

    private static void OnListChanged(DependencyObject element, DependencyPropertyChangedEventArgs e)
    {
        if (element is not TextBox search)
        {
            return;
        }

        search.PreviewKeyDown -= OnSearchKeyDown;
        search.Loaded -= OnSearchLoaded;
        if (e.OldValue is ListBox oldList)
        {
            oldList.SelectionChanged -= OnSelectionChanged;
            oldList.Loaded -= OnListLoaded;
        }

        if (e.NewValue is ListBox list)
        {
            search.PreviewKeyDown += OnSearchKeyDown;
            search.Loaded += OnSearchLoaded;
            list.SelectionChanged += OnSelectionChanged;
            list.Loaded += OnListLoaded;
        }
    }

    private static void OnSearchLoaded(object sender, RoutedEventArgs e)
    {
        // Ctrl+F anywhere in the window focuses the search box.
        var search = (TextBox)sender;
        if (Window.GetWindow(search) is { } window)
        {
            window.PreviewKeyDown -= OnWindowKeyDown;
            window.PreviewKeyDown += OnWindowKeyDown;
            window.SetValue(SearchBoxProperty, search);
        }
    }

    private static readonly DependencyProperty SearchBoxProperty = DependencyProperty.RegisterAttached(
        "SearchBox", typeof(TextBox), typeof(GameListKeyboard));

    private static void OnWindowKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.F && Keyboard.Modifiers == ModifierKeys.Control
            && ((Window)sender).GetValue(SearchBoxProperty) is TextBox search && search.IsVisible)
        {
            search.Focus();
            search.SelectAll();
            e.Handled = true;
        }
    }

    private static void OnSearchKeyDown(object sender, KeyEventArgs e)
    {
        var search = (TextBox)sender;
        if (e.Key == Key.Escape && search.Text.Length > 0)
        {
            search.Clear();
            e.Handled = true;
        }
        else if ((e.Key == Key.Down || e.Key == Key.Enter) && GetList(search) is { Items.Count: > 0 } list)
        {
            if (list.SelectedIndex < 0 || !list.Items.Contains(list.SelectedItem))
            {
                list.SelectedIndex = 0;
            }

            FocusSelected(list);
            e.Handled = true;
        }
    }

    private static void OnListLoaded(object sender, RoutedEventArgs e) => ScrollToSelected((ListBox)sender);

    private static void OnSelectionChanged(object sender, SelectionChangedEventArgs e) => ScrollToSelected((ListBox)sender);

    private static void ScrollToSelected(ListBox list)
    {
        if (list.SelectedItem is { } item)
        {
            list.Dispatcher.BeginInvoke(() => list.ScrollIntoView(item), System.Windows.Threading.DispatcherPriority.Loaded);
        }
    }

    private static void FocusSelected(ListBox list)
    {
        list.ScrollIntoView(list.SelectedItem);
        list.Dispatcher.BeginInvoke(
            () => (list.ItemContainerGenerator.ContainerFromItem(list.SelectedItem) as ListBoxItem)?.Focus(),
            System.Windows.Threading.DispatcherPriority.Loaded);
    }
}
