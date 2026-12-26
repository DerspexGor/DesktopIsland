using DesktopIsland.Services;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace DesktopIsland.UI;

public sealed partial class SettingsWindow : Window
{
    public SettingsWindow()
    {
        InitializeComponent();

        AppWindow.TitleBar.PreferredTheme = Microsoft.UI.Windowing.TitleBarTheme.UseDefaultAppMode;

        AppWindow.SetIcon(Path.Combine(AppContext.BaseDirectory, "Assets", "AppIcon.ico"));

        AppWindow.MoveAndResize(WindowHelper.GetCenteredRect(this, 960, 680));
        Navigation.SelectedItem = Navigation.MenuItems[0];
    }

    private void OnNavigationSelectionChanged(
        NavigationView sender,
        NavigationViewSelectionChangedEventArgs args)
    {
        if (args.SelectedItemContainer?.Tag is string page)
            ShowPage(page);
    }

    private void ShowPage(string page)
    {
        SettingsContent.Content = page switch
        {
            "general" => new GeneralPage(),
            "extensions" => new ExtensionsPage(),
            "about" => new AboutPage(),
            _ => new GeneralPage()
        };
    }
}
