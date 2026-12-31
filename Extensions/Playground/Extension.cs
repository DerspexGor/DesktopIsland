using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace DesktopIsland.Extensions.Playground;

/// <summary>Только для разработки: ручной запуск сигналов в Dock. Регистрируется под #if DEBUG.</summary>
public sealed partial class Extension : IExtension, IDisposable
{
    private readonly Controller _controller = new();

    public string Id => "playground";
    public string Name => "Playground";
    public string Icon => Glyphs.Bug;
    public string IconPath => "Extensions/Playground/Assets/icon.svg";

    // Иначе ExtensionHost срежет приоритет до Normal и High/Critical не проверить
    public NotificationPriority MaxPriority => NotificationPriority.Critical;

    // Ambient включается кнопкой из Expand: нужен для проверки сбоя CreateDockView
    public bool SupportsAmbient => true;
    public bool HasAmbient => _controller.AmbientOn;

    public event Action? AmbientChanged
    {
        add => _controller.AmbientChanged += value;
        remove => _controller.AmbientChanged -= value;
    }

    public void Initialize(IExtensionHost host) => _controller.Attach(host);

    public FrameworkElement CreateDockView()
    {
        if (_controller.TakeDockViewFault())
            throw new InvalidOperationException("Playground: forced CreateDockView failure");

        return new TextBlock { Text = "Playground ambient", VerticalAlignment = VerticalAlignment.Center };
    }

    public FrameworkElement CreateExpandView()
    {
        if (_controller.TakeExpandViewFault())
            throw new InvalidOperationException("Playground: forced CreateExpandView failure");

        return new ExpandView(_controller);
    }

    public void Dispose() => _controller.Dispose();
}
