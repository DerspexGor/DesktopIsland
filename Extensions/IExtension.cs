using Microsoft.UI.Xaml;

namespace DesktopIsland.Extensions;

public interface IExtension
{
    string Id { get; }
    string Name { get; }
    string Icon { get; }

    /// <summary>SVG-иконка, путь от папки приложения. null или нет файла: показывается глиф Icon.</summary>
    string? IconPath => null;

    /// <summary>Расширение умеет показывать Ambient в Dock (есть CreateDockView). Статическое, в отличие от HasAmbient.</summary>
    bool SupportsAmbient => false;

    /// <summary>Есть что показать в Dock сейчас. Меняется во время работы: см. AmbientChanged.</summary>
    bool HasAmbient => false;

    /// <summary>Сколько держать Ambient после потери HasAmbient (защита от мигания).</summary>
    TimeSpan AmbientGrace => TimeSpan.Zero;

    NotificationPriority MaxPriority => NotificationPriority.Normal;

    /// <summary>HasAmbient изменился. Вызывается на UI-потоке.</summary>
    event Action? AmbientChanged { add { } remove { } }

    void Initialize(IExtensionHost host) { }
    FrameworkElement? CreateDockView() => null;
    FrameworkElement CreateExpandView();
}
