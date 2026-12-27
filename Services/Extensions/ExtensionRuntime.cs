using DesktopIsland.Extensions;
using Microsoft.UI.Dispatching;

namespace DesktopIsland.Services;

/// <summary>Сбой расширения: где произошёл, почему (первая строка сообщения) и когда.</summary>
public sealed record ExtensionFailure(string Where, string Message, DateTimeOffset Time);

/// <summary>
/// Единственный источник сведений о сбоях расширений: кто упал, где, почему и когда, плюс хосты расширений.
/// Changed всегда ставится в очередь диспетчера и не вызывается из чужого обработчика: подписчики
/// (Ambient, Expand, Settings) пересчитываются после выхода из стека, где произошёл сбой.
/// MarkFailed можно вызывать с любого потока, остальное только на UI-потоке.
/// </summary>
public sealed class ExtensionRuntime
{
    private readonly DispatcherQueue _ui = DispatcherQueue.GetForCurrentThread();   // создаётся на UI-потоке
    private readonly Dictionary<IExtension, ExtensionFailure> _failures = [];
    private readonly Dictionary<IExtension, ExtensionHost> _hosts = [];
    private bool _changedQueued;

    /// <summary>Набор упавших расширений изменился. Приходит на UI-потоке, всегда отложенно.</summary>
    public event Action? Changed;

    /// <summary>Хосты расширений (включая упавшие: они освобождаются при выходе).</summary>
    public IReadOnlyDictionary<IExtension, ExtensionHost> Hosts => _hosts;

    public void AddHost(IExtension extension, ExtensionHost host) => _hosts[extension] = host;

    public void RemoveHost(IExtension extension) => _hosts.Remove(extension);

    public bool IsFailed(IExtension extension) => _failures.ContainsKey(extension);

    public ExtensionFailure? GetFailure(IExtension extension) =>
        _failures.TryGetValue(extension, out var failure) ? failure : null;

    /// <summary>
    /// Ошибка расширения, после которой оно продолжает работать (заглушка вместо вида, сбой колбэка).
    /// Полный стек в ext-{id}.log, в общий лог короткая запись со ссылкой на него.
    /// </summary>
    public void ReportError(IExtension extension, string where, Exception ex)
    {
        string id = extension.Id;

        if (_hosts.TryGetValue(extension, out var host))
        {
            host.Log.Error($"Failed in {where}", ex, throttleKey: where);
            AppLog.Warn(
                $"Extension '{id}' failed in {where}. Details are in ext-{id}.log.",
                throttleKey: $"ext-error:{id}:{where}");
        }
        else
        {
            // Хоста ещё нет, логгера расширения тоже: полный стек идёт в общий лог
            AppLog.Error($"Extension '{id}' failed in {where}", ex, throttleKey: $"ext-error:{id}:{where}");
        }
    }

    /// <summary>
    /// Расширение сломалось: пишем в лог и исключаем до перезапуска. Карантин: хост перестаёт принимать
    /// сигналы и события, само расширение освобождается (контроллеры при этом останавливают опросы и таймеры).
    /// Подписчики узнают об этом через Changed, уже после выхода из текущего стека.
    /// </summary>
    public void MarkFailed(IExtension extension, string where, Exception ex)
    {
        if (!_ui.HasThreadAccess)
        {
            _ui.TryEnqueue(() => MarkFailed(extension, where, ex));
            return;
        }

        string id = extension.Id;
        _hosts.TryGetValue(extension, out var host);

        if (_failures.ContainsKey(extension))
        {
            // Повторный сбой уже исключённого: стек уже в логе
            string message = $"Failed again in {where}: {ex.GetType().Name}: {ex.Message}";

            if (host is not null)
                host.Log.Warn(message, throttleKey: $"failed-again:{where}");
            else
                AppLog.Warn($"Extension '{id}': {message}", throttleKey: $"failed-again:{id}:{where}");

            return;
        }

        _failures[extension] = new ExtensionFailure(where, Reason(ex), DateTimeOffset.Now);

        if (host is not null)
        {
            host.Log.Error($"Failed in {where}; excluded until restart", ex);
            AppLog.Error($"Extension '{id}' failed in {where}; excluded until restart. Details are in ext-{id}.log.");
        }
        else
        {
            AppLog.Error($"Extension '{id}' failed in {where}; excluded until restart", ex);
        }

        // Освобождаем после выхода из текущего стека: сбой мог произойти внутри самого расширения
        _ui.TryEnqueue(() => Quarantine(extension));

        RaiseChanged();
    }

    private void Quarantine(IExtension extension)
    {
        string id = extension.Id;

        App.Guard($"Extension '{id}' Dispose", () => (extension as IDisposable)?.Dispose());

        if (_hosts.TryGetValue(extension, out var host))
            App.Guard($"Extension '{id}' host quarantine", host.Quarantine);
    }

    /// <summary>Несколько сбоев подряд дают одно уведомление.</summary>
    private void RaiseChanged()
    {
        if (_changedQueued)
            return;

        _changedQueued = true;

        _ui.TryEnqueue(() =>
        {
            _changedQueued = false;
            Changed?.Invoke();
        });
    }

    /// <summary>Первая строка сообщения исключения; если пусто, имя типа.</summary>
    private static string Reason(Exception ex)
    {
        string message = ex.Message ?? "";
        int end = message.IndexOfAny(['\r', '\n']);
        string line = (end < 0 ? message : message[..end]).Trim();

        return line.Length > 0 ? line : ex.GetType().Name;
    }
}
