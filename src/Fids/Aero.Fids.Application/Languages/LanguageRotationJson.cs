using System.Text.Json;
using Aero.Fids.Domain.Settings;

namespace Aero.Fids.Application.Languages;

internal static class LanguageRotationJson
{
    public static string Write(LanguageRotation rotation) => JsonSerializer.Serialize(rotation);

    public static LanguageRotation Read(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
            return LanguageRotation.Off;

        try
        {
            var saved = JsonSerializer.Deserialize<LanguageRotation>(json);
            return saved is { Languages: not null } ? saved : LanguageRotation.Off;
        }
        catch (JsonException)
        {
            // A damaged setting must not take the screens down.
            return LanguageRotation.Off;
        }
    }
}
