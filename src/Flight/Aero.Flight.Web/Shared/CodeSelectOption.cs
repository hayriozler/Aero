namespace Aero.Flight.Web.Shared;

public sealed record CodeSelectOption(string Code, string Label)
{
    public static IEnumerable<CodeSelectOption> FromCodes(IEnumerable<string> codes) =>
        codes.Select(code => new CodeSelectOption(code, code));
}
