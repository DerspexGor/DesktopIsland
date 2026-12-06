using DesktopIsland.Services;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace DesktopIsland.UI;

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
            "general" => new GeneralPage(),
            "extensions" => new ExtensionsPage(),
            "about" => CreatePage(
                "About",
                "DesktopIsland application information."
            ),
            _ => new GeneralPage()
        };
    }

    private static StackPanel CreatePage(string title, string description)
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