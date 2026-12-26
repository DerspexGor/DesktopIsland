using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;

namespace DesktopIsland.Extensions.Docker;

public sealed partial class ExpandView : UserControl
{
    public Controller Controller { get; }

    public ExpandView(Controller controller)
    {
        Controller = controller;
        InitializeComponent();
    }

    private async void OnContainerToggleClick(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { DataContext: ContainerItem item })
            await Controller.ToggleContainerAsync(item);
    }

    private async void OnContainerRestartClick(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { DataContext: ContainerItem item })
            await Controller.RestartContainerAsync(item);
    }

    private void OnRowPointerEntered(object sender, PointerRoutedEventArgs e) => SetHovered(sender, true);

    private void OnRowPointerExited(object sender, PointerRoutedEventArgs e) => SetHovered(sender, false);

    private static void SetHovered(object sender, bool hovered)
    {
        if (sender is FrameworkElement { DataContext: ContainerItem item })
            item.IsHovered = hovered;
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