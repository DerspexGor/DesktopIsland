namespace DesktopIsland.Extensions;

/// <summary>
/// Всё, что расширение знает о приложении. Потокобезопасно: Post/Withdraw/WithdrawAll
/// можно вызывать из любого потока, хост сам перенесёт вызов на UI-поток.
/// </summary>
public interface IExtensionHost
{
    INotificationSink Notifications { get; }

    /// <summary>Expand именно этого расширения сейчас на экране.</summary>
    bool IsExpandShowing { get; }

    /// <summary>
    /// Expand этого расширения показан (true) или скрыт/переключён на другое (false).
    /// При true хост уже снял его Persistent-сигналы: счётчики и флаги расширения сбрасываются здесь.
    /// Вызывается на UI-потоке.
    /// </summary>
    event Action<bool>? ExpandShowingChanged;
    bool IsEnabled { get; }
    event Action<bool>? EnabledChanged;

    /// <summary>
    /// Это расширение сейчас выбранное Ambient: его вид уже в Dock. Решение «слать ли Signal,
    /// который дублирует Ambient» принимает само расширение. Читается на UI-потоке.
    /// </summary>
    bool IsAmbientActive { get; }

    void OpenExpand(string? extensionId = null);
}
