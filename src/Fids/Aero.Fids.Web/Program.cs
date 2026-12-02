using Aero.Fids.Application.Clients;
using Aero.Fids.Application.DisplayClients;
using Aero.Fids.Application.FieldMappings;
using Aero.Fids.Application.Flights;
using Aero.Fids.Application.Signages;
using Aero.Fids.Application.Statuses;
using Aero.Fids.Application.Users;
using Aero.Fids.Domain.Contracts;
using Aero.Fids.Application.Persistence;
using Aero.Fids.Infrastructure;
using Aero.Fids.Web;
using Aero.Fids.Web.BackgroundServices;
using Aero.Fids.Web.Endpoints.Boards;
using Aero.Fids.Web.Endpoints.ConnectedClients;
using Aero.Fids.Web.Endpoints.DisplayClients;
using Aero.Fids.Web.Endpoints.FieldMappings;
using Aero.Fids.Web.Endpoints.Identities;
using Aero.Fids.Web.Endpoints.Images;
using Aero.Fids.Web.Endpoints.Signage;
using Aero.Fids.Web.Endpoints.StatusMappings;
using Aero.ServiceDefaults;
using Aero.Shared.Application.Managers;
using Aero.Shared.Application.Tenancy;
using Aero.Shared.Domain;
using Aero.Shared.Infrastructure.Persistence;
using Aero.Shared.Application.Persistence;
using Aero.Shared.WebUtilities.DependencyInjections;
using Aero.Shared.WebUtilities.EndPoints;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.IdentityModel.Tokens;
using MudBlazor.Services;
using System.Text;

var builder = WebApplication.CreateBuilder(args);

builder.AddServiceDefaults();

builder.Services.AddRazorPages();
builder.Services.AddServerSideBlazor();
builder.Services.AddSignalR();
builder.Services.AddMudServices();
builder.Services.AddHttpContextAccessor();

builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
    .AddCookie(options =>
    {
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
builder.Services.AddFidsInfrastructure(sp => sp.GetRequiredService<FidsTenantResolver>().FidsConnectionString);

const string _publicBoardClientsCorsPolicy = "PublicBoardClients";
builder.Services.AddCors(options => options.AddPolicy(_publicBoardClientsCorsPolicy,
    policy => policy.AllowAnyOrigin().AllowAnyHeader().AllowAnyMethod()));

builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton<IFlightBoardStore, FlightBoardStore>();
builder.Services.AddSingleton<IFieldMappingRegistry>(sp =>
    new FieldMappingRegistry(sp.GetRequiredService<IFidsDbContextFactory>(), sp.GetRequiredService<IInterfaceSettingsManager>()));
builder.Services.AddSingleton<IStatusMappingRegistry>(sp =>
    new StatusMappingRegistry(sp.GetRequiredService<IFidsDbContextFactory>(), sp.GetRequiredService<IInterfaceSettingsManager>()));
builder.Services.AddSingleton<IDisplayClientRegistry>(sp =>
    new DisplayClientRegistry(sp.GetRequiredService<IFidsDbContextFactory>(), sp.GetRequiredService<IInterfaceSettingsManager>()));
builder.Services.AddSingleton<IPublicSignageReader>(sp =>
    new PublicSignageReader(sp.GetRequiredService<IFidsDbContextFactory>(), sp.GetRequiredService<IInterfaceSettingsManager>()));
builder.Services.AddSingleton<IConnectedClientsRegistry, ConnectedClientsRegistry>();
builder.Services.AddHostedService<FlightUpdatesConsumer>();

builder.Services.AddScoped<IDisplayClientService, DisplayClientService>();
builder.Services.AddScoped<IFidsUserService, FidsUserService>();
builder.Services.AddScoped<IFieldMappingService, FieldMappingService>();
builder.Services.AddScoped<IStatusMappingService, StatusMappingService>();
builder.Services.AddScoped<ISignageService, SignageService>();

builder.Services.AddSingleton(new FidsImageOptions(builder.Configuration["Fids:AirlineImagesPath"]));

// https+http (not plain http) — the api project redirects http->https, and HttpClient strips the
// Authorization header when it follows a redirect, turning every authenticated call into a 401.
builder.Services.AddHttpClient<IFlightBoardBootstrapper, FlightBoardBootstrapper>(client =>
    client.BaseAddress = new Uri("https+http://flight-api"));
builder.Services.AddHostedService<EagerBoardBootstrapper>();

builder.AddRabbitMQClient("rabbitmq");

var app = builder.Build();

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
            await ctx.RequestServices.GetRequiredService<FidsTenantResolver>().ResolveAsync(tenant, ctx.RequestAborted);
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
app.MapUserEndpoints();
app.MapFieldMappingEndpoints();
app.MapStatusMappingEndpoints();
app.MapConnectedClientsEndpoints();
app.MapSignageEndpoints();
app.MapAirlineImageEndpoints();
app.MapBlazorHub();
app.MapFallbackToPage("/_Host");

await app.RunAsync();
