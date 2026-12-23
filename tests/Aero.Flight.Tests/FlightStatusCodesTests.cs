using Aero.Flight.Domain.Metadatas;
using Aero.Flight.Web.Services.Flights;

namespace Aero.Flight.Tests;

public class FlightStatusCodesTests
{
    private static HashSet<string> SeededCodes()
    {
        var assembly = System.Reflection.Assembly.Load("Aero.Flight.Migrations");
        var name = assembly.GetManifestResourceNames().Single(n => n.EndsWith("flight_status.csv", StringComparison.Ordinal));
        using var reader = new StreamReader(assembly.GetManifestResourceStream(name)!);
        return reader.ReadToEnd().Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Skip(1)
            .Select(l => l.Split(',')[0].Trim())
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
    }

    [Fact]
    public void Every_status_code_constant_is_in_the_seed_file()
    {
        var seeded = SeededCodes();
        var constants = typeof(FlightStatusCodes).GetFields()
            .Where(f => f.IsLiteral)
            .Select(f => (string)f.GetRawConstantValue()!)
            .ToList();

        Assert.NotEmpty(constants);
        Assert.All(constants, code => Assert.Contains(code, seeded));
    }

    [Fact]
    public void The_screens_lock_the_same_code_the_server_locks() =>
        Assert.Equal(FlightStatusCodes.Invoiced, BilledFlight.InvoicedCode);
}
