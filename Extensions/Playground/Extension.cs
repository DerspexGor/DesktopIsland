using Microsoft.UI.Xaml;

namespace DesktopIsland.Extensions.Playground;

/// <summary>Только для разработки: ручной запуск сигналов в Dock. Регистрируется под #if DEBUG.</summary>
public sealed partial class Extension : IExtension
{
    private readonly Controller _controller = new();

    public string Id => "playground";
    public string Name => "Playground";
    public string Icon => "\uEBE8";

    // Иначе ExtensionHost срежет приоритет до Normal и High/Critical не проверить
    public NotificationPriority MaxPriority => NotificationPriority.Critical;

    public void Initialize(IExtensionHost host) => _controller.Attach(host);

    public FrameworkElement CreateExpandView() => new ExpandView(_controller);
}
