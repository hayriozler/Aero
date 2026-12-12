using Aero.TextMessageParser.Contracts.Responses;
using Aero.TextMessageParser.Domain;

namespace Aero.TextMessageParser.Api.Endpoints;

/// <summary>The processing block of both bag feeds.</summary>
internal static class ProcessingResponses
{
    public static ParsedProcessingResponse? From(EventProcessing? processing, EventTag? tag)
    {
        if (processing?.Info is null && tag is null)
            return null;

        var info = processing?.Info;
        return new ParsedProcessingResponse(NullIfEmpty(info?.SecondaryCode), NullIfEmpty(info?.AgentId), NullIfEmpty(info?.ScannerId),
            NullIfEmpty(info?.ReadLocation), NullIfEmpty(info?.SendLocation), NullIfEmpty(info?.Date), NullIfEmpty(info?.Time),
            tag is null
                ? null
                : new ParsedTagProcessingResponse(tag.LoadUnit, tag.Compartment, tag.LoadSequence, tag.StatusCode,
                    [.. tag.Screening.Select(x => new ParsedScreeningResponse(x.Instruction, x.Result, x.Reason, x.Method, x.Autograph, x.FreeText))]));
    }

    private static string? NullIfEmpty(string? value) => string.IsNullOrEmpty(value) ? null : value;
}
