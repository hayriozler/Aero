using System.Windows.Input;

namespace Aero.Scanner.Mobile.ViewModels;

public sealed class MenuItemViewModel
{
    public required string Title { get; init; }
    public required string Route { get; init; }
    public required Color Background { get; init; }

    /// <summary>The image file (Resources/Images) shown at the left of the row.</summary>
    public string Icon { get; init; } = string.Empty;
    public required ICommand NavigateCommand { get; init; }
}
