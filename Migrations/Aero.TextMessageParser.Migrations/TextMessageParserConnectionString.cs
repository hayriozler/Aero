using Microsoft.Extensions.Configuration;

namespace Aero.TextMessageParser.Migrations;

internal static class TextMessageParserConnectionString
{
    public const string Name = "textmessageparser";

    public static string? Resolve(string[] args)
        => new ConfigurationBuilder()
            .AddUserSecrets(typeof(TextMessageParserConnectionString).Assembly, optional: true)
            .AddEnvironmentVariables()
            .AddCommandLine(args)
            .Build()
            .GetConnectionString(Name);
}
