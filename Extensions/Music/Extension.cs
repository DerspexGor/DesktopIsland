
using DesktopIsland.Extensions.Music.Views;
using Microsoft.UI.Xaml;

namespace DesktopIsland.Extensions.Music;

public sealed partial class Extension : IExtension, IDisposable
{
    private readonly Controller _controller = new();

    public string Id => "music";
    public string Name => "Music";
    public string Icon => "\uE189";
    public bool HasAmbient => true;
    public void Initialize(IExtensionHost host) => _controller.Start(host);

    public FrameworkElement CreateDockView() => new DockView(_controller);

    public FrameworkElement CreateExpandView() => new ExpandView(_controller);

    public void Dispose() => _controller.Dispose();
}
