namespace DesktopIsland.Extensions;

/// <summary>
/// Всё, что расширение знает о приложении. Потокобезопасно: Post/Withdraw/WithdrawAll
/// можно вызывать из любого потока, хост сам перенесёт вызов на UI-поток.
/// </summary>
public interface IExtensionHost
{
    /// <summary>Логгер этого расширения (файл ext-{Id}.log). Категорию выбирает хост по Extension.Id.</summary>
    ILogger Log { get; }
    INotificationSink Notifications { get; }

    /// <summary>
    /// Папка для настроек, кэша и прочих данных расширения. Создаётся при обращении.
    /// Переживает обновление; удаляется, только если пользователь удаляет расширение вместе с данными.
    /// </summary>
    string DataDirectory { get; }

    /// <summary>Expand именно этого расширения сейчас на экране.</summary>
    bool IsExpandShowing { get; }
    bool IsEnabled { get; }

    /// <summary>
    /// Это расширение сейчас выбранное Ambient: его вид уже в Dock. Решение «слать ли Signal,
    /// который дублирует Ambient» принимает само расширение. Читается на UI-потоке.
    /// </summary>
    bool IsAmbientActive { get; }

    /// <summary>
    /// Expand этого расширения показан (true) или скрыт/переключён на другое (false).
    /// При true хост уже снял его Persistent-сигналы: счётчики и флаги расширения сбрасываются здесь.
    /// Вызывается на UI-потоке.
    /// </summary>
    event Action<bool>? ExpandShowingChanged;
    event Action<bool>? EnabledChanged;

    void OpenExpand(string? extensionId = null);
}
