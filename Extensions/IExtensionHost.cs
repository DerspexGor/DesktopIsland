namespace DesktopIsland.Extensions;

public interface IExtensionHost
{
    INotificationSink Notifications { get; }
    void OpenExpand(string? extensionId = null);
}