using DesktopIsland.Common;

namespace DesktopIsland.Extensions;

/// <summary>
/// Base for extension controllers. The host supplies the extension-scoped logger and services
/// once through Attach, so derived controllers can use Log, Host and Notifications directly.
/// </summary>
public abstract class ExtensionController : ObservableBase, IDisposable
{
    private IExtensionHost? _host;
    private bool _disposed;

    protected ILogger Log { get; private set; } = NullLogger.Instance;

    protected IExtensionHost Host => _host
        ?? throw new InvalidOperationException("The controller has not been attached to an extension host.");

    protected INotificationSink Notifications => Host.Notifications;

    protected bool IsAttached => _host is not null;

    protected bool IsDisposed => _disposed;

    public void Attach(IExtensionHost host)
    {
        ArgumentNullException.ThrowIfNull(host);
        ObjectDisposedException.ThrowIf(_disposed, this);

        if (_host is not null)
        {
            if (ReferenceEquals(_host, host))
                return;

            throw new InvalidOperationException("The controller is already attached to another extension host.");
        }

        _host = host;
        Log = host.Log;
        OnAttached();
    }

    protected virtual void OnAttached() { }

    protected virtual void OnDispose() { }

    public void Dispose()
    {
        if (_disposed)
            return;

        _disposed = true;

        try
        {
            OnDispose();
        }
        finally
        {
            GC.SuppressFinalize(this);
        }
    }
}
