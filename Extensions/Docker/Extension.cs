using DesktopIsland.Extensions.Music;
using Microsoft.UI.Xaml;

namespace DesktopIsland.Extensions.Docker;

public sealed class Extension : IExtension, IDisposable
{
    private readonly Controller _controller = new();
    private bool _initialized;

    public string Id => "docker";
    public string Name => "Docker";
    public string Icon => "\uE7B8";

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