namespace Aero.Flight.Web.Services.Flights;

public sealed record FlightResourceCodeOption(string Code, string Label, bool IsDefault = false, bool IsOpenValue = false, bool IsCloseValue = false);
