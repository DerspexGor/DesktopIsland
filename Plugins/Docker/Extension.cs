using Microsoft.UI.Xaml;

namespace DesktopIsland.Extensions.Docker;

public sealed partial class Extension : IExtension, IDisposable
{
    private readonly Controller _controller = new();

    public string Id => "docker";
    public string Name => "Docker";
    public string Icon => Glyphs.Docker;
    public string IconPath => Path.Combine(
        Path.GetDirectoryName(typeof(Extension).Assembly.Location)!, "Assets", "icon.svg");

    public bool SupportsAmbient => true;
    public bool HasAmbient => _controller.HasAmbient;
    public TimeSpan AmbientGrace => TimeSpan.FromSeconds(20);

    public event Action? AmbientChanged
    {
        add => _controller.AmbientChanged += value;
        remove => _controller.AmbientChanged -= value;
    }

    public NotificationPriority MaxPriority => NotificationPriority.High;

    public void Initialize(IExtensionHost host) => _controller.Attach(host);

    public FrameworkElement CreateDockView() => new DockView(_controller);
    public FrameworkElement CreateExpandView() => new ExpandView(_controller);

    public void Dispose() => _controller.Dispose();
}
