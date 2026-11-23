using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace DesktopIsland.Extensions.Docker;

public sealed partial class ExpandView : UserControl
{
    public Controller Controller { get; }

    public ExpandView(Controller controller)
    {
        Controller = controller;
        InitializeComponent();
    }

    // Статистика собирается только пока вид на экране
    private void OnLoaded(object sender, RoutedEventArgs e) => Controller.SetStatsActive(true);

    private void OnUnloaded(object sender, RoutedEventArgs e) => Controller.SetStatsActive(false);

    private async void OnContainerToggleClick(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { DataContext: ContainerItem item })
            await Controller.ToggleContainerAsync(item);
    }

    private async void OnProjectToggleClick(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { DataContext: ProjectItem project })
            await Controller.ToggleProjectAsync(project);
    }

    private async void OnEngineToggleClick(object sender, RoutedEventArgs e)
    {
        StopFlyout.Hide();   // закрыть подтверждение, если нажали «Остановить»
        await Controller.ToggleEngineAsync();
    }
}