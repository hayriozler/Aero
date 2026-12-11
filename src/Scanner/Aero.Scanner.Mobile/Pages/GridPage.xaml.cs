using Aero.Scanner.Mobile.Controls;
using Aero.Scanner.Mobile.ViewModels;

namespace Aero.Scanner.Mobile.Pages;

/// <summary>
/// Shared screen for the list and query pages: header with back and refresh, optional flight picker or the flight the
/// page was opened for, a query box (typed or scanned), error and confirmation lines, a <see cref="DataGrid"/>, an
/// optional action bar and a record count. A page only supplies its columns and how to load its rows.
/// </summary>
public partial class GridPage : ContentPage, IQueryAttributable
{
    protected GridViewModel ViewModel { get; }

    protected GridPage(GridViewModel vm, IReadOnlyList<GridColumn> columns)
    {
        ViewModel = vm;
        InitializeComponent();
        BindingContext = vm;
        DataGridView.Columns = columns;
        DataGridView.RowTapped += async row => await vm.OnRowTappedAsync(row);
        vm.QueryFocusRequested += () => Dispatcher.Dispatch(() => QueryEntry.Focus());
    }

    /// <summary>The flight menu opens these pages with <c>flightId</c> and <c>label</c> of the selected flight.</summary>
    public virtual void ApplyQueryAttributes(IDictionary<string, object> query)
    {
        if (query.TryGetValue("flightId", out var id) && int.TryParse(id?.ToString(), out var flightId) && flightId > 0)
        {
            var label = query.TryGetValue("label", out var text) ? text?.ToString() : null;
            var card = FlightCardViewModel.FromQuery(query);
            FlightCard.Card = card;
            FlightCard.IsVisible = card is not null;
            ViewModel.SetFlight(flightId, label ?? string.Empty, hasFlightCard: card is not null);
        }
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        await ViewModel.InitializeAsync();
    }

    protected override void OnDisappearing()
    {
        base.OnDisappearing();
        ViewModel.Cancel();
    }

    // A scan replaces the previous value: select what is in the box when it takes the focus.
    private void OnQueryFocused(object? sender, FocusEventArgs e) =>
        Dispatcher.Dispatch(() =>
        {
            QueryEntry.CursorPosition = 0;
            QueryEntry.SelectionLength = QueryEntry.Text?.Length ?? 0;
        });
}
