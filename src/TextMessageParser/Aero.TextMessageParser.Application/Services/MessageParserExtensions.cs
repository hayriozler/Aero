using Aero.TextMessageParser.Application.Parsers;
using Aero.TextMessageParser.Application.Parsers.Messages;
using Aero.TextMessageParser.Application.Persistence;
using Aero.TextMessageParser.Domain;

namespace Aero.TextMessageParser.Application.Services;

public static class MessageParserExtensions
{
    private const int _maxDescriptionLength = 250;

    public static TResult? ProcessMessage<TResult>(
        this MessageParser<TResult> parser,
        TextMessage message,
        ITextMessageParserDbContext dbContext)
        where TResult : class
    {
        var result = parser.Parse(message);
        foreach (var error in result.Errors)
        {
            if (error.IsElementError)
                dbContext.ParsedElementErrors.Add(ParsedElementError.Create(message.Id, error.ErrorCode, Describe(error)));
            else
                dbContext.ParsedMessageErrors.Add(ParsedMessageError.Create(message.Id, error.ErrorCode, error.Description));
        }
        foreach (var warning in result.Warnings)
            dbContext.ParsedElementErrors.Add(ParsedElementError.Create(message.Id, warning.ErrorCode, Describe(warning)));
        return result.Value;
    }

    private static string? Describe(ParseError error)
    {
        var description = string.IsNullOrEmpty(error.Line)
            ? error.Description
            : $"{error.Description} | {error.Line}";
        return description is { Length: > _maxDescriptionLength } ? description[.._maxDescriptionLength] : description;
    }
}
