namespace DesktopIsland.Extensions.Docker;

/// <summary>Контейнер перешёл из running в exited/dead. ExitCode: null, если Docker его не сообщил.</summary>
public sealed record ContainerExit(string Id, string Name, int? ExitCode);

/// <summary>
/// Сигналы о падении контейнеров: Transient «что упало» + Persistent со счётчиком «N exited».
/// Controller только сообщает события (ExpectStop, OnExits, Settled, Reset), решения здесь.
/// </summary>
internal sealed class CrashSignals(IExtensionHost host)
{
    private const string CountKey = "exited";

    private readonly HashSet<string> _expected = [];   // остановки из самого приложения: не авария
    private int _unseen;                               // сколько падений пользователь ещё не видел

    /// <summary>Контейнер сейчас будет остановлен из приложения.</summary>
    public void ExpectStop(string id) => _expected.Add(id);

    /// <summary>Действие закончилось: не сработавшие ожидания снимаются, чтобы не проглотить настоящее падение.</summary>
    public void Settled(IEnumerable<string> ids)
    {
        foreach (string id in ids)
            _expected.Remove(id);
    }

    public void OnExits(IReadOnlyList<ContainerExit> exits)
    {
        bool counted = false;

        foreach (var exit in exits)
        {
            if (_expected.Remove(exit.Id))
                continue;                       // остановили сами

            if (exit.ExitCode == 0)
                continue;                       // завершился штатно (job, init): не авария

            if (host.IsExpandShowing)
                continue;                       // пользователь и так видит список

            _unseen++;
            counted = true;

            host.Notifications.Post(new DockNotification(
                Key: $"exit:{exit.Id}",
                Title: exit.Name,
                Subtitle: exit.ExitCode is { } code ? $"Exited with code {code}" : "Exited",
                Glyph: Glyphs.Warning,
                Priority: NotificationPriority.High,
                Mode: NotificationMode.Transient,
                Duration: TimeSpan.FromSeconds(6)));
        }

        // Один Post на пачку: повторный Post Persistent меняет его порядок
        if (counted)
        {
            host.Notifications.Post(new DockNotification(
                Key: CountKey,
                Title: _unseen == 1 ? "1 container exited" : $"{_unseen} containers exited",
                Subtitle: null,
                Glyph: Glyphs.Warning,
                Priority: NotificationPriority.High,
                Mode: NotificationMode.Persistent));
        }
    }

    /// <summary>Выключение или смена context: счётчик, ожидаемые остановки и показанные сигналы больше не нужны.</summary>
    public void Clear()
    {
        _expected.Clear();
        Reset();
    }

    /// <summary>Expand открыт: падения увидены. Persistent хост уже снял, убираем остальное и обнуляем счётчик.</summary>
    public void Reset()
    {
        _unseen = 0;
        host.Notifications.WithdrawAll();
    }
}