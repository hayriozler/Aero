using Aero.Fids.Application;
using Aero.Fids.Application.Clients;
using Aero.Fids.Application.DisplayClients;
using Aero.Fids.Application.FieldMappings;
using Aero.Fids.Application.Flights;
using Aero.Fids.Application.Languages;
using Aero.Fids.Application.ReferenceData;
using Aero.Fids.Application.ScreenDesigns;
using Aero.Fids.Application.Signages;
using Aero.Fids.Application.Settings;
using Aero.Fids.Application.Statuses;
using Aero.Fids.Application.Users;
using Aero.Fids.Domain.Contracts;
using Aero.Fids.Infrastructure;
using Aero.Fids.Web;
using Aero.Fids.Web.BackgroundServices;
using Aero.Fids.Web.Boards;
using Aero.Fids.Web.Endpoints.Boards;
using Aero.Fids.Web.Endpoints.ConnectedClients;
using Aero.Fids.Web.Endpoints.DisplayClients;
using Aero.Fids.Web.Endpoints.FieldMappings;
using Aero.Fids.Web.Endpoints.Identities;
using Aero.Fids.Web.Endpoints.Images;
using Aero.Fids.Web.Endpoints.ScreenDesigns;
using Aero.Fids.Web.Endpoints.Signage;
using Aero.Fids.Web.Endpoints.StatusMappings;
using Aero.Fids.Web.ScreenDesigns;
using Aero.ServiceDefaults;
using Aero.Shared.Application.Tenancy;
using Aero.Shared.WebUtilities.DependencyInjections;
using Aero.Shared.WebUtilities.EndPoints;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Components.Server.Circuits;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.IdentityModel.Tokens;
using MudBlazor.Services;
using System.Text;

var builder = WebApplication.CreateBuilder(args);

builder.AddServiceDefaults();
builder.AddAeroFileLogging("fids-web");

builder.Services.AddRazorPages();
builder.Services.AddServerSideBlazor();
// Screens get only what they show: empty fields are not sent.
builder.Services.AddSignalR().AddJsonProtocol(options =>
    options.PayloadSerializerOptions.DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull);
builder.Services.AddMudServices();
builder.Services.AddHttpContextAccessor();

var dataProtection = builder.Services.AddDataProtection();
if (builder.Configuration["DOTNET_RUNNING_IN_CONTAINER"] != "true") // containers keep the volume at /home/app/.aspnet and the path-based purpose
{
    dataProtection.SetApplicationName("Aero.Fids.Web").PersistKeysToFileSystem(new DirectoryInfo(
        builder.Configuration["DataProtection:KeyPath"]
        ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Aero", "DataProtection-Keys", "Aero.Fids.Web")));
}

builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
    .AddCookie(options =>
    {
        // Its own name: cookies are shared by every port of a host, and Flight.Web signs in on localhost too.
        options.Cookie.Name = "aero.fids.auth";
        options.Cookie.HttpOnly = true;
        options.Cookie.SecurePolicy = CookieSecurePolicy.Always;
        options.Cookie.SameSite = SameSiteMode.Strict;
        options.LoginPath = "/login";
        options.ExpireTimeSpan = TimeSpan.FromHours(8);
        // Requests carrying a bearer token (the /api/fids-auth token API) are authenticated as JWT, everything else by cookie.
        options.ForwardDefaultSelector = ctx =>
            ctx.Request.Headers.Authorization.ToString().StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase)
                ? JwtBearerDefaults.AuthenticationScheme
                : null;
    })
    .AddJwtBearer(options =>
    {
        var jwt = builder.Configuration.GetSection("Jwt");
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidateAudience = true,
            ValidateLifetime = true,
            ValidateIssuerSigningKey = true,
            ValidIssuer = jwt["Issuer"],
            ValidAudience = jwt["Audience"],
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwt["Key"] ?? string.Empty)),
        };
    });
builder.Services.AddAntiforgery(options => options.Cookie.Name = "aero.fids.antiforgery");
builder.Services.AddAuthorization();
builder.Services.AddCascadingAuthenticationState();

var tenantConnectionString = builder.Configuration.GetConnectionString("tenant")
    ?? throw new InvalidOperationException("Connection string 'tenant' is not configured.");
var tenancyEncryptionKey = builder.Configuration["Tenancy:EncryptionKey"]
    ?? throw new InvalidOperationException("Tenancy:EncryptionKey is not configured.");

builder.Services.AddTenant(tenantConnectionString, tenancyEncryptionKey);
builder.Services.AddScoped<ITenantContext, TenantContext>();
builder.Services.AddSharedAuth(builder.Configuration);
builder.Services.AddUserManagement();

builder.Services.AddScoped<FidsTenantResolver>();
builder.Services.AddScoped<CircuitHandler, FidsTenantCircuitHandler>();
builder.Services.AddFidsInfrastructure(sp => sp.GetRequiredService<FidsTenantResolver>().FidsConnectionString);

const string _publicBoardClientsCorsPolicy = "PublicBoardClients";
builder.Services.AddCors(options => options.AddPolicy(_publicBoardClientsCorsPolicy,
    policy => policy.AllowAnyOrigin().AllowAnyHeader().AllowAnyMethod()));

builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton<ITenantTimeZones, TenantTimeZones>();
builder.Services.AddSingleton<ITenantTimeZoneLoader, TenantTimeZoneLoader>();
builder.Services.AddSingleton<IFlightBoardStore, FlightBoardStore>();
// Singletons that serve every tenant: they get the tenant id per call and look it up in the tenant store.
builder.Services.AddSingleton<IFieldMappingRegistry, FieldMappingRegistry>();
builder.Services.AddSingleton<IStatusMappingRegistry, StatusMappingRegistry>();
builder.Services.AddSingleton<IDisplayClientRegistry, DisplayClientRegistry>();
builder.Services.AddSingleton<IPublicSignageReader, PublicSignageReader>();
builder.Services.AddSingleton<IBaseScreenDesigns>(new FileBaseScreenDesigns(Path.Combine(AppContext.BaseDirectory, "BaseScreenDesigns")));
builder.Services.AddSingleton(sp => new ScreenDesignKit(
    Path.Combine(AppContext.BaseDirectory, "ScreenDesignKit"), sp.GetRequiredService<IWebHostEnvironment>().WebRootFileProvider));
builder.Services.AddSingleton<IScreenDesignResolver, ScreenDesignResolver>();
builder.Services.AddSingleton<IScreenDesignNotifier, ScreenDesignNotifier>();
builder.Services.AddSingleton<IConnectedClientsRegistry, ConnectedClientsRegistry>();
builder.Services.AddHostedService<FlightUpdatesConsumer>();

builder.Services.AddScoped<IDisplayClientService, DisplayClientService>();
builder.Services.AddScoped<IFidsUserService, FidsUserService>();
builder.Services.AddScoped<IFieldMappingService, FieldMappingService>();
builder.Services.AddScoped<IStatusMappingService, StatusMappingService>();
builder.Services.AddScoped<ISettingsService, SettingsService>();
builder.Services.AddSingleton<IRemarkStyleReader, RemarkStyleReader>();
builder.Services.AddScoped<ISignageService, SignageService>();
builder.Services.AddScoped<IScreenDesignService, ScreenDesignService>();
builder.Services.AddSingleton<IScreenLanguageRegistry, ScreenLanguageRegistry>();
builder.Services.AddScoped<IScreenLanguageService, ScreenLanguageService>();
builder.Services.AddSingleton<ILanguagePublisher, HubLanguagePublisher>();
builder.Services.AddSingleton<LanguageRotator>();
builder.Services.AddHostedService<LanguageRotationService>();

builder.Services.AddSingleton(new FidsImageOptions(builder.Configuration["Fids:AirlineImagesPath"]));

// https+http (not plain http) — the api project redirects http->https, and HttpClient strips the
// Authorization header when it follows a redirect, turning every authenticated call into a 401.
// The bootstrapper keeps its session and bootstrap caches in the instance, so it must be a singleton; it
// gets its HttpClient from the factory by name. (A typed client is transient and would give every screen
// connection its own empty caches.)
builder.Services.AddHttpClient(FlightApiHttpClients.ClientName, client =>
    client.BaseAddress = FlightApiGateway.BaseAddress(builder.Configuration))
    .AddFlightApiGatewayPrefix(builder.Configuration);
builder.Services.AddSingleton<IFlightApiHttpClients, FlightApiHttpClients>();
builder.Services.AddSingleton(new FlightApiClientSettings(builder.Configuration["FlightApi:ClientSecret"]));
builder.Services.AddSingleton<IFlightApiSessions, FlightApiSessions>();
builder.Services.AddSingleton<IReferenceDataStore, ReferenceDataStore>();
builder.Services.AddSingleton<IFlightBoardBootstrapper, FlightBoardBootstrapper>();
builder.Services.AddHostedService<EagerBoardBootstrapper>();
builder.Services.AddSingleton<BoardPublisher>();
builder.Services.AddSingleton<ScreenRestarter>();
builder.Services.AddSingleton<BoardReloader>();
builder.Services.AddHostedService<FlightBoardEvictionService>();
builder.Services.AddHostedService<MetadataUpdatesConsumer>();
builder.Services.AddHostedService<ReferenceDataRefreshService>();

builder.AddRabbitMQClient("rabbitmq");

var app = builder.Build();

app.LogAeroLifetime();
app.UseAeroRequestLogging();

// Configure the HTTP request pipeline.
if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error");
    // The default HSTS value is 30 days. You may want to change this for production scenarios, see https://aka.ms/aspnetcore-hsts.
    app.UseHsts();
}

app.UseHttpsRedirection();

app.UseDefaultFiles();
app.UseStaticFiles();

app.UseRouting();

app.UseCors(_publicBoardClientsCorsPolicy);

app.UseAuthentication();

// Resolves the signed-in user's tenant once per circuit/request, before any FidsDbContext use.
app.Use(async (ctx, next) =>
{
    // Anonymous token-API calls (login, refresh) have no claim yet, so they name the tenant in a header.
    var tenantId = ctx.User.FindFirst(FidsClaimTypes.Tenant)?.Value;
    if (string.IsNullOrEmpty(tenantId) && ctx.Request.Path.StartsWithSegments("/api/fids-auth"))
        tenantId = ctx.Request.Headers["X-Tenant-Id"].ToString();
    if (!string.IsNullOrEmpty(tenantId))
    {
        var tenant = await ctx.RequestServices.GetRequiredService<ITenantStore>().FindAsync(tenantId, ctx.RequestAborted);
        if (tenant is not null)
        {
            await ctx.RequestServices.GetRequiredService<FidsTenantResolver>().ResolveAsync(tenant, ctx.RequestAborted);
            using var tenantScope = app.Logger.BeginTenantScope(tenant.Id);
            await next(ctx);
            return;
        }
    }
    await next(ctx);
});

app.UseAuthorization();
app.UseAntiforgery();

app.MapDefaultEndpoints();
app.MapBoardEndpoints();
app.MapCookieAuthEndpoints();
app.MapAuthEndpoints("/api/fids-auth");
app.MapDisplayClientEndpoints();
app.MapIdentityUserEndpoints();
app.MapFieldMappingEndpoints();
app.MapStatusMappingEndpoints();
app.MapConnectedClientsEndpoints();
app.MapSignageEndpoints();
app.MapScreenDesignEndpoints();
app.MapAirlineImageEndpoints();
app.MapBlazorHub();
app.MapFallbackToPage("/_Host");

await app.RunAsync();
