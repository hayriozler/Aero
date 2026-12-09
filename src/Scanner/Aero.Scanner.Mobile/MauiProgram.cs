using Aero.Scanner.Mobile.Config;
using Aero.Scanner.Mobile.Localization;
using Aero.Scanner.Mobile.Pages;
using Aero.Scanner.Mobile.Services;
using Aero.Scanner.Mobile.ViewModels;
using CommunityToolkit.Maui;
using Microsoft.Extensions.Logging;

namespace Aero.Scanner.Mobile;

public static class MauiProgram
{
    public static MauiApp CreateMauiApp()
    {
        var builder = MauiApp.CreateBuilder();

        builder
            .UseMauiApp<App>()
            .UseMauiCommunityToolkit()
            .ConfigureFonts(fonts =>
            {
                fonts.AddFont("OpenSans-Regular.ttf", "OpenSansRegular");
                fonts.AddFont("OpenSans-Semibold.ttf", "OpenSansSemibold");
            });

        var config = AppConfig.Load();
        Strings.SetLanguage(config.Language);

        builder.Services.AddSingleton(config);
        builder.Services.AddSingleton<MainMenuViewModel>();
        builder.Services.AddTransient<LoginViewModel>();

        // Network: "auth" is the plain client for sign-in and refresh; ApiClient adds the bearer token and refreshes on 401.
        // An invalid GatewayUrl is reported by App.CreateWindow; the placeholder only keeps DI construction from throwing.
        var gateway = Uri.TryCreate(config.GatewayUrl.Trim().TrimEnd('/') + "/", UriKind.Absolute, out var parsed)
            ? parsed
            : new Uri("http://config.invalid/");
        builder.Services.AddSingleton<ITokenStore, SecureTokenStore>();
        builder.Services.AddSingleton<AuthService>();
        builder.Services.AddTransient<AuthHandler>();
        // Login, refresh and logout name the airport in X-Tenant-Id; every other call carries it in the access token.
        builder.Services.AddHttpClient(AuthService.HttpClientName, c =>
        {
            c.BaseAddress = gateway;
            c.Timeout = TimeSpan.FromSeconds(30);
            c.DefaultRequestHeaders.Add("X-Tenant-Id", config.Tenant.Trim());
        });
        builder.Services.AddHttpClient<ApiClient>(c => { c.BaseAddress = gateway; c.Timeout = TimeSpan.FromSeconds(30); })
            .AddHttpMessageHandler<AuthHandler>();

        builder.Services.AddSingleton<AppShell>();

        // Pages
        builder.Services.AddTransient<LoginPage>();
        builder.Services.AddTransient<MainMenuPage>();
        builder.Services.AddTransient<ArrivalFlightsPage>();
        builder.Services.AddTransient<DepartureFlightsPage>();
        builder.Services.AddTransient<VehicleListPage>();
        builder.Services.AddTransient<AddVehiclePage>();
        builder.Services.AddTransient<FlightMenuPage>();
        builder.Services.AddTransient<StatusPage>();
        builder.Services.AddTransient<BagActivationQueryPage>();
        builder.Services.AddTransient<DownloadBaggagePage>();
        builder.Services.AddTransient<DepartureStatusPage>();
        builder.Services.AddTransient<ForceLoadPage>();
        builder.Services.AddTransient<PassengerQueryPage>();
        builder.Services.AddTransient<BaggageToUnloadPage>();
        builder.Services.AddTransient<DeviceQueryPage>();
        builder.Services.AddTransient<ConnectionBaggagePage>();

#if DEBUG
        builder.Logging.AddDebug();
#endif

        return builder.Build();
    }
}
