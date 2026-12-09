using Aero.Scanner.Mobile.ViewModels;

namespace Aero.Scanner.Mobile.Controls;

public enum MenuKey { Up, Down, Enter }

/// <summary>A page that reacts to the hardware keys of the handheld (the activity forwards them to the current page).</summary>
public interface IKeyNavigable
{
    /// <summary>True when the key was used and must not reach the system.</summary>
    bool HandleKey(MenuKey key);
}

/// <summary>Up / Down move the highlight of a menu list, Enter opens the highlighted entry.</summary>
public static class MenuKeyboard
{
    public static bool Handle(CollectionView list, MenuKey key)
    {
        if (list.ItemsSource is not IReadOnlyList<MenuItemViewModel> items || items.Count == 0) return false;

        var index = list.SelectedItem is MenuItemViewModel current ? IndexOf(items, current) : -1;
        switch (key)
        {
            case MenuKey.Down:
                Select(list, items, Math.Min(index + 1, items.Count - 1));
                return true;
            case MenuKey.Up:
                Select(list, items, Math.Max(index - 1, 0));
                return true;
            default:
                if (index < 0) return false;
                var item = items[index];
                if (item.NavigateCommand.CanExecute(item.Route)) item.NavigateCommand.Execute(item.Route);
                return true;
        }
    }

    /// <summary>The first entry is highlighted when the menu opens, so Enter works straight away.</summary>
    public static void SelectFirst(CollectionView list)
    {
        if (list.SelectedItem is null && list.ItemsSource is IReadOnlyList<MenuItemViewModel> { Count: > 0 } items)
            list.SelectedItem = items[0];
    }

    private static void Select(CollectionView list, IReadOnlyList<MenuItemViewModel> items, int index)
    {
        list.SelectedItem = items[index];
        list.ScrollTo(index, position: ScrollToPosition.MakeVisible, animate: false);
    }

    private static int IndexOf(IReadOnlyList<MenuItemViewModel> items, MenuItemViewModel item)
    {
        for (var i = 0; i < items.Count; i++)
            if (ReferenceEquals(items[i], item)) return i;
        return -1;
    }
}
