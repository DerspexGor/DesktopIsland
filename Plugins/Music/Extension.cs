using Microsoft.UI.Xaml;
using System.ComponentModel;

namespace DesktopIsland.Extensions.Music;

public sealed partial class Extension : IExtension, IDisposable
{
    private readonly Controller _controller = new();

    public Extension() => _controller.PropertyChanged += OnControllerPropertyChanged;

    public string Id => "music";
    public string Name => "Music";
    public string Icon => Glyphs.Music;
    public string IconPath => Path.Combine(
        Path.GetDirectoryName(typeof(Extension).Assembly.Location)!, "Assets", "icon.svg");

    public bool SupportsAmbient => true;
    // Есть media session: пауза сессию не убирает
    public bool HasAmbient => _controller.IsAvailable;
    public TimeSpan AmbientGrace => TimeSpan.FromSeconds(3);

    public event Action? AmbientChanged;

    public void Initialize(IExtensionHost host) => _controller.Attach(host);

    public FrameworkElement CreateDockView() => new DockView(_controller);

    public FrameworkElement CreateExpandView() => new ExpandView(_controller);

    private void OnControllerPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(Controller.IsAvailable))
            AmbientChanged?.Invoke();
    }

    public void Dispose()
    {
        _controller.PropertyChanged -= OnControllerPropertyChanged;
        _controller.Dispose();
    }
}
