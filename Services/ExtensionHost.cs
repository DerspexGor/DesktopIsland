using DesktopIsland.Extensions;

namespace DesktopIsland.Services;

public sealed class ExtensionHost(IExtension extension, NotificationHub hub) : IExtensionHost, INotificationSink
{
    public INotificationSink Notifications => this;

    public void OpenExpand(string? extensionId = null) =>
        App.Instance.WindowManager.ShowExpand(extensionId ?? extension.Id);

    void INotificationSink.Post(DockNotification n)
    {
        if (n.Mode == NotificationMode.Transient
            && App.Instance.WindowManager.IsExpandShowing(extension.Id))
            return;

        hub.Post(n with
        {
            Key = Prefix(n.Key),
            Priority = (NotificationPriority)Math.Min((int)n.Priority, (int)extension.MaxPriority),
            OnClick = n.OnClick ?? (() => OpenExpand())
        });
    }

    void INotificationSink.Withdraw(string key) => hub.Withdraw(Prefix(key));

    private string Prefix(string key) => $"{extension.Id}:{key}";
}