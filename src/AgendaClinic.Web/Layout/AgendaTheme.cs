using MudBlazor;

namespace AgendaClinic.Web.Layout;

/// <summary>Brand theme: the same blue as the desktop client.</summary>
public static class AgendaTheme
{
    /// <summary>Theme instance.</summary>
    public static readonly MudTheme Theme = new()
    {
        PaletteLight = new PaletteLight
        {
            Primary = "#1E5AA8",
            Secondary = "#0F766E",
            Tertiary = "#6D28D9",
            AppbarBackground = "#1E5AA8",
            Background = "#F5F7FA",
            DrawerBackground = "#FFFFFF",
            Error = "#C62828",
        },
        LayoutProperties = new LayoutProperties
        {
            DefaultBorderRadius = "8px",
        },
        Typography = new Typography
        {
            Default = new DefaultTypography
            {
                FontFamily = ["Segoe UI", "system-ui", "-apple-system", "Roboto", "Helvetica Neue", "Arial", "sans-serif"],
            },
        },
    };
}
