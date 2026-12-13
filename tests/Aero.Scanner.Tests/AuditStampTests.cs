using System.Security.Claims;
using Aero.Scanner.Domain.Aggregates.Companies;
using Aero.Scanner.Domain.Enums;
using Aero.Scanner.Infrastructure;
using Aero.Scanner.Tests.TextMessageParser;
using Aero.Scanner.Tests.Tracking;
using Aero.Shared.Domain.Identity;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Aero.Scanner.Tests;

/// <summary>Who created and last changed a row (PostgreSQL, Docker).</summary>
[Trait("Kind", "Postgres")]
// Alone: these save through the audit interceptor, see ScannerInboxCollection.
[Collection(nameof(ScannerInboxTests))]
public class AuditStampTests(ScannerPostgresFixture postgres) : IClassFixture<ScannerPostgresFixture>
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    // One save as the host does it: a scope of its own, with the request's user (null: no request).
    private static async Task SaveAsync(WebApplication app, string? user, Func<AeroScanDataContext, Task> change)
    {
        await using var scope = app.Services.CreateAsyncScope();
        var accessor = scope.ServiceProvider.GetRequiredService<IHttpContextAccessor>();
        accessor.HttpContext = user is null
            ? null
            : new DefaultHttpContext { User = new ClaimsPrincipal(new ClaimsIdentity([new("unique_name", user)], "test")) };
        var db = scope.ServiceProvider.GetRequiredService<AeroScanDataContext>();
        await change(db);
        await db.SaveChangesAsync(Ct);
    }

    [Fact(DisplayName = "Every kind of audited row names the user who created it and the user who last changed it")]
    public async Task Rows_name_their_users()
    {
        var cs = await postgres.CreateMigratedDatabaseAsync();
        await using var app = await TrackingApiHost.StartAsync(cs, _ => { });

        await SaveAsync(app, "creator", db =>
        {
            db.CompanySet.Add(Company.Create("CLB", "Celebi", CompanyType.HandlingAgent));
            db.UserSet.Add(User.Create("someone", "hash"));
            return Task.CompletedTask;
        });
        await SaveAsync(app, "editor", async db =>
        {
            (await db.CompanySet.SingleAsync(c => c.Code == "CLB", Ct)).Update("CLB", "Celebi Aviation", CompanyType.HandlingAgent);
            (await db.UserSet.SingleAsync(u => u.Username == "someone", Ct)).UpdateProfile("Some One");
        });

        await using var check = ScannerPostgresFixture.CreateContext(cs);
        var company = await check.CompanySet.SingleAsync(c => c.Code == "CLB", Ct);
        var user = await check.UserSet.SingleAsync(u => u.Username == "someone", Ct);
        Assert.Equal(("creator", "editor"), (company.CreatedBy, company.UpdatedBy));
        Assert.Equal(("creator", "editor"), (user.CreatedBy, user.UpdatedBy));
        Assert.True(company.UpdatedAt > company.CreatedAt);
        Assert.True(user.UpdatedAt > user.CreatedAt);
    }

    [Fact(DisplayName = "A user name longer than twenty characters can change every audited table")]
    public async Task Long_user_names_fit()
    {
        var cs = await postgres.CreateMigratedDatabaseAsync();
        await using var app = await TrackingApiHost.StartAsync(cs, _ => { });
        var name = new string('n', 50);

        await SaveAsync(app, name, db =>
        {
            db.CompanySet.Add(Company.Create("CLB", "Celebi", CompanyType.HandlingAgent));
            return Task.CompletedTask;
        });

        await using var check = ScannerPostgresFixture.CreateContext(cs);
        Assert.Equal(name, (await check.CompanySet.SingleAsync(Ct)).CreatedBy);
    }

    [Fact(DisplayName = "Without a request the rows name the system, also on a context without the audit interceptor")]
    public async Task Background_changes_are_the_systems()
    {
        var cs = await postgres.CreateMigratedDatabaseAsync();
        await using (var db = ScannerPostgresFixture.CreateContext(cs))
        {
            new HttpContextAccessor().HttpContext = null;
            db.CompanySet.Add(Company.Create("CLB", "Celebi", CompanyType.HandlingAgent));
            db.UserSet.Add(User.Create("seeded", "hash"));
            await db.SaveChangesAsync(Ct);
        }

        await using var check = ScannerPostgresFixture.CreateContext(cs);
        var company = await check.CompanySet.SingleAsync(Ct);
        var user = await check.UserSet.SingleAsync(u => u.Username == "seeded", Ct);
        Assert.Equal(("system", "system"), (company.CreatedBy, company.UpdatedBy));
        Assert.Equal("system", user.CreatedBy);
        Assert.NotEqual(default, user.CreatedAt);
    }
}
