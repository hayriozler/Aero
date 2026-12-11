using System.Security.Cryptography;
using System.Text;

namespace Aero.TextMessageParser.Domain;

/// <summary>
/// Identity of a message text for duplicate detection: SHA-256 of the normalised body. Normalising means one line-ending
/// style (LF), every run of white space collapsed to one space, every line trimmed and empty lines dropped. When the text has
/// a transport envelope (lines before the message identifier, or after the END line) only the body is hashed.
/// </summary>
public static class TextMessageHash
{
    public const int HexLength = 64;

    public static string Normalize(string text, string? headerIdentifier = null)
    {
        var lines = new List<string>();
        foreach (var raw in text.Split(Consts.LineSeparators))
        {
            var line = CollapseWhiteSpace(raw);
            if (line.Length > 0)
                lines.Add(line);
        }

        if (headerIdentifier is { Length: > 0 })
        {
            var first = lines.FindIndex(l => l == headerIdentifier);
            var last = lines.FindLastIndex(l => l == Consts.END + headerIdentifier);
            if (first >= 0 && last > first)
                lines = lines.GetRange(first, last - first + 1);
        }
        return string.Join('\n', lines);
    }

    public static string Compute(string text, string? headerIdentifier = null) =>
        Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(Normalize(text, headerIdentifier))));

    private static string CollapseWhiteSpace(string line)
    {
        var sb = new StringBuilder(line.Length);
        var pendingSpace = false;
        foreach (var c in line)
        {
            if (char.IsWhiteSpace(c))
            {
                pendingSpace = sb.Length > 0;
                continue;
            }
            if (pendingSpace)
                sb.Append(' ');
            pendingSpace = false;
            sb.Append(c);
        }
        return sb.ToString();
    }
}
