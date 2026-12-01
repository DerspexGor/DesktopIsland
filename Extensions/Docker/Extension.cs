using Microsoft.UI.Xaml;

namespace DesktopIsland.Extensions.Docker;

public sealed partial class Extension : IExtension, IDisposable
{
    private readonly Controller _controller = new();
    private bool _initialized;
    public void Initialize(IExtensionHost host) => _controller.Attach(host);

    public string Id => "docker";
    public string Name => "Docker";
    public string Icon => "\uE7B8";
    public bool HasAmbient => true;
    public NotificationPriority MaxPriority => NotificationPriority.High;

    public FrameworkElement CreateDockView()
    {
        EnsureInitialized();
        return new DockView(_controller);
    }

    public FrameworkElement CreateExpandView()
    {
        EnsureInitialized();
        return new ExpandView(_controller);
    }

    public void Dispose() => _controller.Dispose();

    private void EnsureInitialized()
    {
        if (_initialized)
            return;

        _initialized = true;
        _ = _controller.InitializeAsync();
    }
}