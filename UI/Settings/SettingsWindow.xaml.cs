using DesktopIsland.Services;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace DesktopIsland.UI;

public sealed partial class SettingsWindow : Window
{
    public SettingsWindow()
    {
        InitializeComponent();

        ApplyTheme();
        App.Instance.Settings.Changed += ApplyTheme;
        Closed += (_, _) => App.Instance.Settings.Changed -= ApplyTheme;

        AppWindow.SetIcon(Path.Combine(AppContext.BaseDirectory, "Assets", "AppIcon.ico"));

        AppWindow.MoveAndResize(WindowHelper.GetCenteredRect(this, 960, 680));
        Navigation.SelectedItem = Navigation.MenuItems[0];
    }

    private void ApplyTheme()
    {
        ThemeHelper.Apply(this);
        AppWindow.TitleBar.PreferredTheme = ThemeHelper.TitleBar;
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
            "appearance" => new AppearancePage(),
            "extensions" => new ExtensionsPage(),
            "about" => new AboutPage(),
            _ => new GeneralPage()
        };
    }

    public void Select(string tag) =>
        Navigation.SelectedItem = Navigation.MenuItems
            .OfType<NavigationViewItem>()
            .First(i => (string)i.Tag == tag);
}
