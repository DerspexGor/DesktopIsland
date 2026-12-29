using DesktopIsland.Services;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;

namespace DesktopIsland.UI;

/// <summary>Тема из настроек для Expand и Settings.</summary>
internal static class ThemeHelper
{
    public static void Apply(Window window)
    {
        if (window.Content is FrameworkElement root)
        {
            root.RequestedTheme = App.Instance.Settings.Current.Theme switch
            {
                AppTheme.Light => ElementTheme.Light,
                AppTheme.Dark => ElementTheme.Dark,
                _ => ElementTheme.Default
            };
        }
    }

    public static TitleBarTheme TitleBar => App.Instance.Settings.Current.Theme switch
    {
        AppTheme.Light => TitleBarTheme.Light,
        AppTheme.Dark => TitleBarTheme.Dark,
        _ => TitleBarTheme.UseDefaultAppMode
    };
}
