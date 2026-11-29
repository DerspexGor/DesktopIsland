using Microsoft.UI.Xaml;

namespace DesktopIsland.Extensions;

public interface IExtension
{
    string Id { get; }
    string Name { get; }
    string Icon { get; }

    bool HasAmbient => false;

    NotificationPriority MaxPriority => NotificationPriority.Normal;
    void Initialize(IExtensionHost host) { }
    FrameworkElement? CreateDockView() => null;
    FrameworkElement CreateExpandView();
}