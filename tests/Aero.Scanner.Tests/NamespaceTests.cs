using Aero.Scanner.Contracts.Dtos;
using Aero.Scanner.Domain.Enums;

namespace Aero.Scanner.Tests;

public class NamespaceTests
{
    [Fact]
    public void Contracts_assembly_uses_the_Contracts_namespace_only()
    {
        var assembly = typeof(AirlineHandlingContractDto).Assembly;

        Assert.Equal("Aero.Scanner.Contracts", assembly.GetName().Name);
        Assert.All(
            assembly.GetExportedTypes(),
            type => Assert.StartsWith("Aero.Scanner.Contracts", type.Namespace));
    }

    [Fact]
    public void Domain_assembly_uses_the_Domain_namespace_only()
    {
        var assembly = typeof(BaggageClass).Assembly;

        Assert.All(
            assembly.GetExportedTypes(),
            type => Assert.StartsWith("Aero.Scanner.Domain", type.Namespace));
    }
}
