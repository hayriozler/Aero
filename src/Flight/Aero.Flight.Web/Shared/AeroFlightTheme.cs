using MudBlazor;

namespace Aero.Flight.Web.Shared;

// Light operations theme with a navy side menu. The same colors are CSS variables in wwwroot/css/aerodesk.css; change both together.
public static class AeroFlightTheme
{
    private const string _fontStack = "\"Inter\", system-ui, -apple-system, \"Segoe UI\", sans-serif";

    public static readonly MudTheme Default = new()
    {
        PaletteLight = new PaletteLight
        {
            Primary = "#1d6fe0",
            PrimaryContrastText = "#ffffff",
            Secondary = "#5b6f8c",
            SecondaryContrastText = "#ffffff",
            Tertiary = "#0e9384",
            Info = "#0284c7",
            Success = "#16a34a",
            Warning = "#d97706",
            WarningContrastText = "#ffffff",
            Error = "#dc2626",
            Dark = "#0f2a4a",

            Background = "#f3f6fa",
            BackgroundGray = "#eef2f8",
            Surface = "#ffffff",
            AppbarBackground = "#ffffff",
            AppbarText = "#0f2340",
            DrawerBackground = "#f3f6fa",
            DrawerText = "#0f2340",
            DrawerIcon = "#5b6f8c",

            TextPrimary = "#0f2340",
            TextSecondary = "#5b6f8c",
            TextDisabled = "#9aa9bf",
            ActionDefault = "#5b6f8c",

            Divider = "#e3e9f2",
            DividerLight = "#edf1f7",
            LinesDefault = "#e3e9f2",
            LinesInputs = "#cfd9e7",
            TableLines = "#edf1f7",
            TableHover = "#1d6fe00d",
            TableStriped = "#f7f9fc",
        },
        Typography = new Typography
        {
            Default = new DefaultTypography { FontFamily = [_fontStack] },
            Body1 = new Body1Typography { FontFamily = [_fontStack] },
            Body2 = new Body2Typography { FontFamily = [_fontStack] },
            Button = new ButtonTypography { FontFamily = [_fontStack], FontWeight = "600", TextTransform = "none" },
            H1 = new H1Typography { FontFamily = [_fontStack], FontWeight = "600" },
            H2 = new H2Typography { FontFamily = [_fontStack], FontWeight = "600" },
            H3 = new H3Typography { FontFamily = [_fontStack], FontWeight = "600" },
            H4 = new H4Typography { FontFamily = [_fontStack], FontWeight = "600" },
            H5 = new H5Typography { FontFamily = [_fontStack], FontWeight = "600" },
            H6 = new H6Typography { FontFamily = [_fontStack], FontWeight = "600" },
            Subtitle1 = new Subtitle1Typography { FontFamily = [_fontStack], FontWeight = "600" },
            Subtitle2 = new Subtitle2Typography { FontFamily = [_fontStack], FontWeight = "600" },
        },
        LayoutProperties = new LayoutProperties
        {
            DefaultBorderRadius = "10px",
        },
    };
}
