
using DesktopIsland.Extensions.Music.Views;
using Microsoft.UI.Xaml;

namespace DesktopIsland.Extensions.Music;

public sealed partial class Extension : IExtension, IDisposable
{
    private readonly Controller _controller = new();
    private bool _initialized;

    public string Id => "music";
    public string Name => "Music";
    public string Icon => "\uE189";
    public bool HasAmbient => true;
    public void Initialize(IExtensionHost host) => _controller.Attach(host);

    private void EnsureInitialized()
    {
        if (_initialized)
            return;

        _initialized = true;
        _ = _controller.InitializeAsync();
    }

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
}
