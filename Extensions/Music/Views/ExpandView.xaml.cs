using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace DesktopIsland.Extensions.Music.Views;

public sealed partial class ExpandView : UserControl
{
    private readonly Controller _controller;

    public ExpandView(Controller controller)
    {
        _controller = controller;
        InitializeComponent();
        DataContext = controller;
    }

    private async void OnPreviousClicked(
        object sender,
        RoutedEventArgs e)
    {
        await _controller.PreviousAsync();
    }

    private async void OnPlayPauseClicked(
        object sender,
        RoutedEventArgs e)
    {
        await _controller.TogglePlayPauseAsync();
    }

    private async void OnNextClicked(
        object sender,
        RoutedEventArgs e)
    {
        await _controller.NextAsync();
    }

    private async void OnStopClicked(
        object sender,
        RoutedEventArgs e)
    {
        await _controller.StopAsync();
    }
}
