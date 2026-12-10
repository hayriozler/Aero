using Aero.Scanner.Mobile.Pages;

namespace Aero.Scanner.Mobile.Controls;

/// <summary>The flight card (number, date, route, status, time) shown at the top of the flight pages.</summary>
public partial class FlightCardView : ContentView
{
    public static readonly BindableProperty CardProperty =
        BindableProperty.Create(nameof(Card), typeof(FlightCardViewModel), typeof(FlightCardView));

    public FlightCardView() => InitializeComponent();

    public FlightCardViewModel? Card
    {
        get => (FlightCardViewModel?)GetValue(CardProperty);
        set => SetValue(CardProperty, value);
    }
}
