using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media.Animation;

namespace DesktopIsland.Extensions.Music.Views;

public sealed partial class DockView : UserControl
{
    public Controller Controller { get; }

    public DockView(Controller controller)
    {
        Controller = controller;
        InitializeComponent();
    }

    private async void OnPlayPauseClicked(
        object sender,
        RoutedEventArgs e)
    {
        await Controller.TogglePlayPauseAsync();
    }


    private async void OnPreviousClicked(
        object sender,
        RoutedEventArgs e)
    {
        await Controller.PreviousAsync();
    }

    private async void OnNextClicked(
        object sender,
        RoutedEventArgs e)
    {
        await Controller.NextAsync();
    }
}
