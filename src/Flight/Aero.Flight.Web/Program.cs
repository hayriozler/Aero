using Aero.Flight.Web.Endpoints.Auth;
using Aero.Flight.Web.Services;
using Aero.Flight.Web.Services.Flights;
using Aero.Flight.Web.Services.Identity;
using Aero.Flight.Web.Services.Metadatas;
using Aero.Flight.Web.Services.Rules;
using Aero.Flight.Web.Services.SeasonalFlightSchedules;
using Aero.Flight.Web.Services.Settings;
using Aero.ServiceDefaults;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.DataProtection;
using MudBlazor.Services;
using System.Security.Claims;

var builder = WebApplication.CreateBuilder(args);

builder.WebHost.ConfigureKestrel(o => o.AddServerHeader = false);

builder.AddServiceDefaults();
builder.AddAeroFileLogging("flight-web");

builder.Services.AddRazorPages();
builder.Services.AddMudServices();
builder.Services.AddHttpContextAccessor();
builder.Services.AddMemoryCache();

var dataProtection = builder.Services.AddDataProtection();
if (builder.Configuration["DOTNET_RUNNING_IN_CONTAINER"] != "true") // containers keep the volume at /home/app/.aspnet and the path-based purpose
{
    dataProtection.SetApplicationName("Aero.Flight.Web").PersistKeysToFileSystem(new DirectoryInfo(
        builder.Configuration["DataProtection:KeyPath"]
        ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Aero", "DataProtection-Keys", "Aero.Flight.Web")));
}

builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
    .AddCookie(options =>
    {
        // Its own name: cookies are shared by every port of a host, and Fids.Web signs in on localhost too.
        options.Cookie.Name = "aero.flight.auth";
        options.Cookie.HttpOnly = true;
        options.Cookie.SecurePolicy = CookieSecurePolicy.Always;
        options.Cookie.SameSite = SameSiteMode.Strict;
        options.LoginPath = "/login";
        options.ExpireTimeSpan = TimeSpan.FromHours(8);
        options.Events = new CookieAuthenticationEvents
        {
            OnValidatePrincipal = async context =>
            {
                var expiresClaim = context.Principal?.FindFirst("api_token_expires")?.Value;
                if (expiresClaim is not null
                    && DateTimeOffset.TryParse(expiresClaim, out var expiresAt)
                    && expiresAt <= DateTimeOffset.UtcNow)
                {
                    context.RejectPrincipal();
                    await context.HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
                }
            },
        };
    });
builder.Services.AddAntiforgery(options => options.Cookie.Name = "aero.flight.antiforgery");
builder.Services.AddAuthorization();
builder.Services.AddCascadingAuthenticationState();
// Every client here talks to the Flight API, through the gateway (api-gateway, route /flight).
var remoteApi = FlightApiGateway.BaseAddress(builder.Configuration);
builder.Services.AddFlightApiGatewayPrefixToAllClients(builder.Configuration);
builder.Services.AddHttpClient<IApiClient, ApiClient>(client =>
{
    client.BaseAddress = remoteApi;
});

builder.Services.AddHttpClient<MetadataDataClient>(client =>
{
    client.BaseAddress = remoteApi;
});
// One per user session: lookup lists are kept for at most 5 seconds (see CachingMetadataClient).
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddScoped<IMetadataClient>(sp =>
    new CachingMetadataClient(sp.GetRequiredService<MetadataDataClient>(), sp.GetRequiredService<TimeProvider>()));

builder.Services.AddHttpClient<IAirlineExtrasClient, AirlineExtrasClient>(client =>
{
    client.BaseAddress = remoteApi;
});

builder.Services.AddHttpClient<IAirportImagesClient, AirportImagesClient>(client =>
{
    client.BaseAddress = remoteApi;
});

builder.Services.AddHttpClient<ICompanyExtrasClient, CompanyExtrasClient>(client =>
{
    client.BaseAddress = remoteApi;
});

builder.Services.AddScoped<PermissionsState>();
builder.Services.AddHttpClient<IPermissionsClient, PermissionsClient>(client =>
{
    client.BaseAddress = remoteApi;
});

builder.Services.AddHttpClient<IRulesClient, RulesClient>(client =>
{
    client.BaseAddress = remoteApi;
});

builder.Services.AddHttpClient<ISettingsClient, SettingsClient>(client =>
{
    client.BaseAddress = remoteApi;
});

builder.Services.AddScoped<MovementsFilterState>();
builder.Services.AddHttpClient<IFlightsClient, FlightsClient>(client =>
{
    client.BaseAddress = remoteApi;
});

builder.Services.AddHttpClient<ISeasonalFlightScheduleClient, SeasonalFlightScheduleClient>(client =>
{
    client.BaseAddress = remoteApi;
});
builder.Services.AddRazorComponents()
                .AddInteractiveServerComponents();

var app = builder.Build();

app.LogAeroLifetime();
app.UseAeroRequestLogging();

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error");
    app.UseHsts();
}

app.UseStaticFiles();
app.UseHttpsRedirection();
app.UseRouting();

app.UseAuthentication();

// A cookie can outlive the backend JWT it carries (OnValidatePrincipal signs it out mid-request).
// If that happens right as /login renders, the antiforgery token gets minted against a user that
// no longer matches by the time the form posts. Force a clean, anonymous render instead.
app.Use(async (ctx, next) =>
{
    if (HttpMethods.IsGet(ctx.Request.Method)
        && ctx.Request.Path.Equals("/login", StringComparison.OrdinalIgnoreCase)
        && ctx.User.Identity?.IsAuthenticated == true)
    {
        await ctx.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
        ctx.User = new ClaimsPrincipal(new ClaimsIdentity());
    }
    await next(ctx);
});

app.UseAuthorization();
app.UseAntiforgery();
app.MapAuthEndpoints();
app.MapRazorPages();

app.MapDefaultEndpoints();


app.MapRazorComponents<Aero.Flight.Web.App>()
    .AddInteractiveServerRenderMode()
    .WithStaticAssets();

await app.RunAsync();
