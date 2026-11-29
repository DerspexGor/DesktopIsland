using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace DesktopIsland.Extensions.Music.Views;

public sealed partial class ExpandView : UserControl
{
    public Controller Controller { get; }

    public ExpandView(Controller controller)
    {
        Controller = controller;
        InitializeComponent();
    }

    // Позиция обновляется только пока вид на экране
    private void OnLoaded(object sender, RoutedEventArgs e) => Controller.SetExpandActive(true);

    private void OnUnloaded(object sender, RoutedEventArgs e) => Controller.SetExpandActive(false);

    private async void OnPreviousClicked(
        object sender,
        RoutedEventArgs e)
    {
        await Controller.PreviousAsync();
    }

    private async void OnPlayPauseClicked(
        object sender,
        RoutedEventArgs e)
    {
        await Controller.TogglePlayPauseAsync();
    }

    private async void OnNextClicked(
        object sender,
        RoutedEventArgs e)
    {
        await Controller.NextAsync();
    }

    private async void OnStopClicked(
        object sender,
        RoutedEventArgs e)
    {
        await Controller.StopAsync();
    }
}
