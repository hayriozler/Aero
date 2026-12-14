using Aero.Flight.Application.Metadatas.Validators;
using Aero.Flight.Contracts.Metadatas;
using Aero.Flight.Contracts.Requests.Metadatas;
using Aero.Flight.Domain.Metadatas;
using Aero.Flight.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Aero.Flight.Tests;

public class HandlingUnitTests
{
    [Fact]
    public void Codes_are_unique_and_fit_the_column()
    {
        Assert.Equal(HandlingUnits.All.Count, HandlingUnits.All.Select(u => u.Code.ToUpperInvariant()).Distinct().Count());
        Assert.All(HandlingUnits.All, u => Assert.InRange(u.Code.Length, 1, 15));
    }

    [Theory]
    [InlineData("WCH", "KG", true)]
    [InlineData("WCH", "kg", true)]
    [InlineData("WCH", "Per wheelchair", false)]
    [InlineData("WCH", "", false)]
    [InlineData("OLD", "Per wheelchair", true)] // unchanged value on the record that already holds it
    [InlineData("OLD", "Per stretcher", false)]
    public async Task Unit_must_be_known_unless_the_service_already_has_it(string code, string unit, bool valid)
    {
        await using var db = new AeroFlightDbContext(new DbContextOptionsBuilder<AeroFlightDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options);
        var old = HandlingService.Create("OLD");
        old.Update("Per wheelchair", null);
        db.Add(old);
        await db.SaveChangesAsync(TestContext.Current.CancellationToken);

        var result = await new HandlingServiceRequestValidator(db)
            .ValidateAsync(new HandlingServiceRequest(code, unit, null), TestContext.Current.CancellationToken);

        Assert.Equal(valid, result.IsValid);
    }
}
