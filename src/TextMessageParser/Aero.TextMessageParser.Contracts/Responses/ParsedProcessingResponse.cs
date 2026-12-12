namespace Aero.TextMessageParser.Contracts.Responses;

/// <summary>
/// What a BPM says about how the bag was processed: the .J element of the message (who, where and when, as sent: the date is
/// ddMMM, the time ends in L for local or Z for UTC) and <see cref="Tag"/>, the data of this one bag. Events stored before
/// contract version 2 have no <see cref="Tag"/>.
/// </summary>
public sealed record ParsedProcessingResponse(
    string? SecondaryCode = null,
    string? AgentId = null,
    string? ScannerId = null,
    string? ReadLocation = null,
    string? SendLocation = null,
    string? ProcessedDate = null,
    string? ProcessedTime = null,
    ParsedTagProcessingResponse? Tag = null);

/// <summary>The .U (load unit, compartment), .Q (load sequence), .B (status code) and .X (screening) of one bag.</summary>
public sealed record ParsedTagProcessingResponse(
    string? LoadUnit = null,
    string? Compartment = null,
    string? LoadSequence = null,
    string? StatusCode = null,
    List<ParsedScreeningResponse>? Screening = null);

/// <summary>One .X security screening element.</summary>
public sealed record ParsedScreeningResponse(
    string? Instruction,
    string? Result,
    string? Reason,
    string? Method,
    string? Autograph,
    string? FreeText);
