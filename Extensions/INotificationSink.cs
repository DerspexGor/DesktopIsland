namespace DesktopIsland.Extensions;

public interface INotificationSink
{
    void Post(DockNotification notification);
    void Withdraw(string key);
    void WithdrawAll();
}