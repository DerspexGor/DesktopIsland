
using DesktopIsland.Extensions.Music;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace DesktopIsland.Extensions.Music.Views;

public sealed partial class DockView : UserControl
{
    private readonly Controller _controller;

    public DockView(Controller controller)
    {
        InitializeComponent();

        _controller = controller;
        DataContext = controller;
    }

    private async void OnPlayPauseClicked(
        object sender,
        RoutedEventArgs e)
    {
        await _controller.TogglePlayPauseAsync();
    }


    private async void OnPreviousClicked(
        object sender,
        RoutedEventArgs e)
    {
        await _controller.PreviousAsync();
    }

    private async void OnNextClicked(
        object sender,
        RoutedEventArgs e)
    {
        await _controller.NextAsync();
    }

}
