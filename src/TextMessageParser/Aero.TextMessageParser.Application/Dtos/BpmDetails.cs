namespace Aero.TextMessageParser.Application.Dtos;

/// <summary>.J Processing Information (RP1745 5.8).</summary>
public sealed record ProcessingInfoDto(string SecondaryCode, string AgentId, string ScannerId,
    string Date, string Time, string ReadLocation, string SendLocation);

/// <summary>.U Loading Data (RP1745 5.8).</summary>
public sealed record LoadUnitDto(string StowageDeviceId, string Compartment, string BagType, char? Class,
    string Destination, string Sealed, string ConnectionAirline, string ConnectionFlight,
    string ConnectionDate, string ConnectionDestination);

/// <summary>.X Security Screening (RP1745 5.8).</summary>
public sealed record ScreeningDto(string Instruction, string Result, string Reason, string Method, string Autograph, string FreeText);

/// <summary>.B Baggage Irregularities (RP1745 5.8): status code, 10-digit tag number and number of consecutive tags.</summary>
public sealed record BagIrregularityDto(string StatusCode, string TagNumber, string ConsecutiveTags);
