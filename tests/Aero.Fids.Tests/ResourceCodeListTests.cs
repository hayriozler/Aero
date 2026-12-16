using Aero.Fids.Application.Flights;
using Aero.Fids.Domain.ReferenceData;
using System.Text.Json;

namespace Aero.Fids.Tests;

public class ResourceCodeListTests
{
    [Theory]
    [InlineData(null, "")]
    [InlineData("101-104, 110", "101,102,103,104,110")]
    [InlineData("A1-A3", "A1,A2,A3")]
    [InlineData("8-9", "08,09")]
    [InlineData("B7", "B7")]
    [InlineData("A1-B3", "A1-B3")]
    public void A_list_as_the_flight_api_writes_it_gives_each_resource_code(string? value, string expected)
    {
        ResourceInfo[] known = [Resource("08"), Resource("09")];

        Assert.Equal(expected, string.Join(',', ResourceCodeList.Parse(value, known)));
    }

    private static ResourceInfo Resource(string code) =>
        JsonSerializer.Deserialize<ResourceInfo>($$"""{"code":"{{code}}"}""", JsonSerializerOptions.Web)!;
}
