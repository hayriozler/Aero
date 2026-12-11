using Aero.TextMessageParser.Application.Dtos;
using Aero.TextMessageParser.Domain;

namespace Aero.TextMessageParser.Application.Parsers.Messages.Bsms;

internal static class BsmMapper
{
    public static DepartureBagDto ToDepartureBag(long messageId, ElementResult[] elementResults, string messageName)
    {
        var fields = BsmFields.Read(elementResults);
        var sourceIndicator = RequireSourceIndicator(fields, messageName, messageId);
        return new DepartureBagDto(
            messageId,
            fields.AckRequest, fields.AuthorityToLoad, fields.AuthorityToTransport,
            sourceIndicator, fields.SourceAirport,
            fields.AirlineCode, fields.FlightNumber, fields.FlightIataDate, fields.Destination,
            fields.BagTagStatus, fields.BagTags,
            fields.Onwards,
            fields.PassengerStatus, fields.PassengerName, fields.PassengerSecurityNumber, fields.PassengerSequenceNumber, fields.PassengerClass,
            fields.SeatNumber, fields.BaggageWeight, fields.PassengerProfileStatus,
            fields.ProcessingInfo, fields.LoadUnits, fields.Irregularities, fields.LoadSequenceNumbers,
            fields.PartNumber, fields.PnrAddress, fields.Inbounds);
    }

    public static BagRemovalDto ToBagRemoval(long messageId, ElementResult[] elementResults, string messageName)
    {
        var fields = BsmFields.Read(elementResults);
        var sourceIndicator = RequireSourceIndicator(fields, messageName, messageId);
        return new BagRemovalDto(
            messageId,
            fields.AckRequest,
            sourceIndicator, fields.SourceAirport,
            fields.AirlineCode, fields.FlightNumber, fields.FlightIataDate, fields.Destination,
            fields.BagTags, fields.PartNumber, fields.Onwards, fields.Inbounds);
    }

    private static char RequireSourceIndicator(BsmFields fields, string messageName, long messageId)
        => fields.SourceIndicator
           ?? throw new InvalidOperationException($"{messageName} {messageId}: BaggageSourceElement (SourceIndicator) is required but missing");
}
