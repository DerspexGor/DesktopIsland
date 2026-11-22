
using DesktopIsland.Services;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Windows.Graphics;

namespace DesktopIsland.Windows;

public sealed partial class SettingsWindow : Window
{
    public SettingsWindow()
    {
        InitializeComponent();

        AppWindow.SetIcon("Assets/AppIcon.ico");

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
            "general" => CreatePage(
                "General",
                "General DesktopIsland application settings."
            ),

            "dock" => CreatePage(
                "Dock",
                "Configure Dock behavior and interaction."
            ),

            "extensions" => CreatePage(
                "Extensions",
                "Manage installed extensions."
            ),

            "appearance" => CreatePage(
                "Appearance",
                "Customize the appearance of DesktopIsland."
            ),

            "about" => CreatePage(
                "About",
                "DesktopIsland application information."
            ),

            _ => CreatePage("General", "General application settings.")
        };
    }

    private static FrameworkElement CreatePage(string title, string description)
    {
        return new StackPanel
        {
            Spacing = 8,
            Children =
            {
                new TextBlock
                {
                    Text = title,
                    FontSize = 26,
                    FontWeight = Microsoft.UI.Text.FontWeights.SemiBold
                },
                new TextBlock
                {
                    Text = description,
                    Foreground = (Microsoft.UI.Xaml.Media.Brush)
                        Application.Current.Resources[
                            "TextFillColorSecondaryBrush"
                        ]
                }
            }
        };
    }
}
