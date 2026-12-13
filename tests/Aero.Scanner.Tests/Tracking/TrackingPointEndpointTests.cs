using System.Net;
using Aero.Scanner.Api.Endpoints;
using Aero.Scanner.Contracts.Dtos;
using Aero.Scanner.Contracts.Requests;
using Aero.Scanner.Tests.TextMessageParser;
using Aero.Scanner.Contracts.Consts;
using Microsoft.EntityFrameworkCore;

namespace Aero.Scanner.Tests.Tracking;

/// <summary>The tracking point endpoints with the real policies, validators and database wiring (PostgreSQL, Docker).</summary>
[Trait("Kind", "Postgres")]
public class TrackingPointEndpointTests(ScannerPostgresFixture postgres) : IClassFixture<ScannerPostgresFixture>
{
    private const string _points = "/api/tracking/points";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact(DisplayName = "An administrator maintains points and aliases; a ramp supervisor only reads; a point is deactivated, not removed")]
    public async Task Maintain_points()
    {
        var cs = await postgres.CreateMigratedDatabaseAsync();
        await using var app = await TrackingApiHost.StartAsync(cs, app => app.MapTrackingPointEndpoints());
        using var admin = TrackingApiHost.Client(app, SystemDefinedRoles.Admin);
        using var ramp = TrackingApiHost.Client(app, SystemDefinedRoles.RamSupervisor);
        using var anonymous = TrackingApiHost.Client(app, null);
        var create = new CreateTrackingPointRequest(null, " t1 ", "t1-mu-12", "Make-up 12", "makeup", "None", "Departure");

        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync(_points, Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await ramp.PostAsJsonAsync(_points, create, Ct)).StatusCode);
        // A number is not the name of a value.
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsJsonAsync(_points, create with { PointType = "3" }, Ct)).StatusCode);

        var created = await admin.PostAsJsonAsync(_points, create, Ct);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var point = (await created.Content.ReadFromJsonAsync<TrackingPointDto>(Ct))!;
        // Without an airport code the point is at the tenant's home airport.
        Assert.Equal(("AYT", "T1", "T1-MU-12", "MakeUp", true), (point.AirportCode, point.TerminalCode, point.Code, point.PointType, point.IsActive));
        Assert.Equal(HttpStatusCode.Conflict, (await admin.PostAsJsonAsync(_points, create, Ct)).StatusCode);

        var update = new UpdateTrackingPointRequest("AYT", null, "T1-MU-12", "Make-up twelve", "MakeUp", "Load", "Departure", true, true, true);
        Assert.Equal(HttpStatusCode.OK, (await admin.PutAsJsonAsync($"{_points}/{point.Id}", update, Ct)).StatusCode);
        var read = (await ramp.GetFromJsonAsync<TrackingPointDto>($"{_points}/{point.Id}", Ct))!;
        Assert.Equal(("Load", null, true, true), (read.Stage753, read.TerminalCode, read.RequiresContainer, read.CountsAsAircraftLoad));

        var aliases = $"{_points}/{point.Id}/aliases";
        var added = await admin.PostAsJsonAsync(aliases, new CreateTrackingPointAliasRequest("bhs-mu12"), Ct);
        Assert.Equal(HttpStatusCode.Created, added.StatusCode);
        var alias = (await added.Content.ReadFromJsonAsync<TrackingPointAliasDto>(Ct))!;
        Assert.Equal("BHS-MU12", alias.Code);
        Assert.Equal(HttpStatusCode.Conflict, (await admin.PostAsJsonAsync(aliases, new CreateTrackingPointAliasRequest("BHS-MU12"), Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await admin.PostAsJsonAsync($"{_points}/999/aliases", new CreateTrackingPointAliasRequest("X"), Ct)).StatusCode);
        Assert.Equal([alias], await ramp.GetFromJsonAsync<List<TrackingPointAliasDto>>(aliases, Ct));
        Assert.Equal(HttpStatusCode.NoContent, (await admin.DeleteAsync($"{aliases}/{alias.Id}", Ct)).StatusCode);

        Assert.Equal(HttpStatusCode.Forbidden, (await ramp.DeleteAsync($"{_points}/{point.Id}", Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await admin.DeleteAsync($"{_points}/{point.Id}", Ct)).StatusCode);
        Assert.Empty((await ramp.GetFromJsonAsync<List<TrackingPointDto>>(_points, Ct))!);
        Assert.False(Assert.Single((await ramp.GetFromJsonAsync<List<TrackingPointDto>>(_points + "?includeInactive=true", Ct))!).IsActive);

        await using var db = ScannerPostgresFixture.CreateContext(cs);
        Assert.Equal(3, await db.TrackingPointLogSet.CountAsync(Ct));      // added, changed, deactivated
        Assert.Equal(2, await db.TrackingPointAliasLogSet.CountAsync(Ct)); // added, removed
    }
}
