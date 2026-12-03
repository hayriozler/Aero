using System.Reflection;

namespace Aero.Scanner.Tests;

// Contracts keeps its own copies of the Domain enums it exposes, and EnumMappings converts with a plain cast.
// These tests fail when someone adds, renames or renumbers a member on one side only.
public class EnumMappingsTests
{
    private static readonly Assembly _contracts = typeof(Contracts.Enums.ScanType).Assembly;
    private static readonly Assembly _domain = typeof(Domain.Enums.BaggageClass).Assembly;

    public static TheoryData<string> ContractEnums()
    {
        var data = new TheoryData<string>();
        foreach (var type in _contracts.GetTypes().Where(t => t.IsEnum && t.Namespace == "Aero.Scanner.Contracts.Enums"))
            data.Add(type.Name);
        return data;
    }

    [Theory]
    [MemberData(nameof(ContractEnums))]
    public void Contract_enum_matches_its_domain_enum(string name)
    {
        var contract = _contracts.GetType($"Aero.Scanner.Contracts.Enums.{name}", throwOnError: true)!;
        var domain = _domain.GetType($"Aero.Scanner.Domain.Enums.{name}");

        // ScanType has no Domain counterpart: only the scan API uses it.
        if (domain is null)
        {
            Assert.Equal("ScanType", name);
            return;
        }

        Assert.Equal(Members(domain), Members(contract));
    }

    private static Dictionary<string, long> Members(Type enumType) =>
        Enum.GetNames(enumType).ToDictionary(n => n, n => Convert.ToInt64(Enum.Parse(enumType, n)));
}
