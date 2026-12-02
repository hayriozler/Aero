namespace Aero.TextMessageParser.Contracts.Responses;

public sealed record ParsedBaggageWeightResponse(
    string? Indicator,
    string? CheckedBagCount,
    string? CheckedWeight,
    string? UncheckedWeight,
    string? Unit,
    string? Length,
    string? Width,
    string? Height,
    string? BaggageTypeCode);
