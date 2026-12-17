using System.Net;

namespace DesktopIsland.Extensions.Docker;

// Подключение к Engine активного context, опрос списка контейнеров, CPU и память.
public sealed partial class Controller
{
    private static readonly TimeSpan ListInterval = TimeSpan.FromSeconds(3);
    private static readonly TimeSpan StatsInterval = TimeSpan.FromSeconds(3);

    // Context перечитывается не реже, чем раз в ContextTtl: `docker context update` не трогает config.json
    private static readonly TimeSpan ContextTtl = TimeSpan.FromSeconds(10);

    // После сбоя подключения к не-pipe context (ssh, tcp) не пытаемся снова сразу: каждая попытка запускает docker/ssh
    private static readonly TimeSpan RemoteRetry = TimeSpan.FromSeconds(15);

    // 503 может быть по разным причинам: CLI спрашиваем не чаще, чем раз в PauseCheckInterval
    private static readonly TimeSpan PauseCheckInterval = TimeSpan.FromSeconds(5);

    // Подключение к Engine активного context. Меняется только в RefreshAsync (под _refreshGate),
    // поэтому опросы не гоняются друг с другом. Всё на UI-потоке.
    private readonly SemaphoreSlim _refreshGate = new(1, 1);
    private DockerEndpoint? _endpoint;
    private DockerClient? _docker;
    private DateTime _resolvedAt = DateTime.MinValue;
    private DateTime _configStamp;
    private DateTime _retryAfter = DateTime.MinValue;
    private DateTime _pauseCheckedAt = DateTime.MinValue;
    private string? _lastFailure;

    // ───────────── Подключение ─────────────

    /// <summary>Выбросить клиент: следующая попытка создаст новый (старый pooled-коннект мог протухнуть).</summary>
    private void DropClient()
    {
        _docker?.Dispose();
        _docker = null;
    }

    private void ResetConnection()
    {
        DropClient();
        _endpoint = null;
        CanManageDesktop = false;
        _retryAfter = DateTime.MinValue;
        _resolvedAt = DateTime.MinValue;
        ContextName = "";
    }

    /// <summary>
    /// Переключается на endpoint. Другой context = другой Engine: клиент, список и сигналы прежнего не нужны.
    /// Незавершённые запросы старого клиента отменяются в его Dispose.
    /// </summary>
    private void UseEndpoint(DockerEndpoint? endpoint)
    {
        if (Equals(_endpoint, endpoint))
            return;

        bool hadEndpoint = _endpoint is not null;

        DropClient();
        _endpoint = endpoint;
        _retryAfter = DateTime.MinValue;
        CanManageDesktop = false;
        ContextName = endpoint?.ContextName ?? "";

        if (!hadEndpoint)
            return;

        _groups.Apply([]);
        _signals?.Clear();

        if (!IsEngineBusy)
        {
            Engine = EngineState.Unknown;
            StatusText = "Connecting…";
        }
    }

    /// <summary>
    /// Активный context. Кэш сбрасывается, если изменился config.json, истёк ContextTtl
    /// или предыдущее чтение не удалось (_endpoint == null).
    /// </summary>
    private async Task<DockerEndpoint> ResolveEndpointAsync(CancellationToken ct)
    {
        var stamp = DockerCli.ConfigStamp();

        if (_endpoint is not null
            && stamp == _configStamp
            && DateTime.UtcNow - _resolvedAt < ContextTtl)
        {
            return _endpoint;
        }

        var endpoint = await DockerCli.GetContextAsync(null, ct);

        _configStamp = stamp;      // stamp прочитан до inspect: изменение во время него заметим на следующем тике
        _resolvedAt = DateTime.UtcNow;
        return endpoint;
    }

    private void ShowCliMissing()
    {
        ResetConnection();
        _groups.Apply([]);
        IsCliMissing = true;
        Engine = EngineState.Unknown;
        StatusText = "Docker CLI not installed";
    }

    private void MarkUnavailable(string reason, string status = "Docker engine unavailable")
    {
        // Во время запуска/остановки Docker Desktop состояние не трогаем
        if (IsEngineBusy)
            return;

        _groups.Apply([]);
        UnavailableReason = reason;
        Engine = EngineState.Unavailable;
        StatusText = status;
    }

    private static string FirstLine(string text)
    {
        int end = text.IndexOfAny(['\r', '\n']);
        return (end < 0 ? text : text[..end]).Trim();
    }

    /// <summary>HttpClient оборачивает причину в несколько исключений: показываем самую глубокую.</summary>
    private static string InnermostMessage(Exception ex)
    {
        while (ex.InnerException is { } inner)
            ex = inner;

        return FirstLine(ex.Message);
    }

    /// <summary>
    /// Desktop на паузе? Пока флаг стоит, CLI не запускается: снятие паузы заметит успешный запрос списка.
    /// </summary>
    private async Task<bool> CheckDesktopPausedAsync(CancellationToken ct)
    {
        if (IsDesktopPaused)
            return true;

        if (DateTime.UtcNow - _pauseCheckedAt < PauseCheckInterval)
            return false;

        _pauseCheckedAt = DateTime.UtcNow;

        string? status = await DockerCli.GetDesktopStatusAsync(Log, ct);
        return string.Equals(status, "paused", StringComparison.OrdinalIgnoreCase);
    }

    // ───────────── Опрос ─────────────

    /// <summary>tick сразу, затем каждые interval, пока не отменят. name: часть ключа throttle в логе.</summary>
    private async Task PollAsync(
        string name, TimeSpan interval, Func<CancellationToken, Task> tick, CancellationToken ct)
    {
        try
        {
            using var timer = new PeriodicTimer(interval);

            do
            {
                try
                {
                    await tick(ct);
                }
                catch (OperationCanceledException) when (ct.IsCancellationRequested)
                {
                    throw;
                }
                catch (Exception ex)
                {
                    // Опрос не должен умирать молча: пишем не чаще раза в минуту и пробуем на следующем тике
                    Log.Error($"Docker {name} poll failed", ex, throttleKey: $"poll:{name}");
                }
            }
            while (await timer.WaitForNextTickAsync(ct));
        }
        catch (OperationCanceledException)
        {
            // расширение выключили
        }
    }

    private async Task RefreshAsync(CancellationToken ct)
    {
        await _refreshGate.WaitAsync(ct);

        try
        {
            await RefreshCoreAsync(ct);
        }
        finally
        {
            _refreshGate.Release();
        }
    }

    private async Task RefreshCoreAsync(CancellationToken ct)
    {
        // CLI проверяем отдельно от Engine
        if (!DockerCli.IsInstalled())
        {
            ShowCliMissing();
            return;
        }

        IsCliMissing = false;

        DockerEndpoint endpoint;

        try
        {
            endpoint = await ResolveEndpointAsync(ct);
        }
        catch (DockerCliNotFoundException)
        {
            ShowCliMissing();
            return;
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            Log.Warn("Docker context read failed", ex, throttleKey: "docker-context");

            // Активный context не прочитался: не подставляем никакой другой Engine
            CanManageDesktop = false;
            UseEndpoint(null);
            MarkUnavailable($"Couldn't read the active Docker context: {FirstLine(ex.Message)}");
            return;
        }

        // Расширение могли выключить, пока ждали CLI: состояние после Stop() не трогаем
        ct.ThrowIfCancellationRequested();

        UseEndpoint(endpoint);

        // Desktop-интеграция: только если активный Engine принадлежит Desktop и его команды работают
        bool canManage = endpoint.IsDockerDesktop && await DockerCli.HasDesktopCliAsync(Log, ct);
        ct.ThrowIfCancellationRequested();
        CanManageDesktop = canManage;

        // Недавний сбой не-pipe context: состояние остаётся прежним до следующей попытки
        if (DateTime.UtcNow < _retryAfter)
            return;

        var docker = _docker ??= new DockerClient(endpoint);
        List<ContainerInfo>? list = null;
        Exception? failure = null;
        string? detail = null;

        if (docker.CanConnect)
        {
            try
            {
                list = await docker.GetContainersAsync(ct);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                failure = ex;
                detail = InnermostMessage(ex);

                // Недоступный Engine (пауза, остановлен) ожидаем: пишем смену причины, а не каждый тик
                if (detail != _lastFailure)
                {
                    _lastFailure = detail;
                    Log.Warn($"Engine connection failed: {detail}", ex is HttpRequestException or IOException ? null : ex);
                }
            }
        }

        ct.ThrowIfCancellationRequested();

        if (list is null)
        {
            // Клиент пересоздаётся при следующей попытке: после перезапуска Engine старое соединение недействительно
            DropClient();

            if (!endpoint.TryGetPipe(out _, out _))
                _retryAfter = DateTime.UtcNow + RemoteRetry;

            // 503 от Docker Desktop: возможно, Pause. Она не снимается `docker desktop start`
            bool paused = CanManageDesktop
                && failure is HttpRequestException { StatusCode: HttpStatusCode.ServiceUnavailable }
                && await CheckDesktopPausedAsync(ct);

            ct.ThrowIfCancellationRequested();
            IsDesktopPaused = paused;

            if (IsDesktopPaused)
            {
                MarkUnavailable(
                    detail ?? "Docker Desktop is paused. Resume it from the Docker menu or Dashboard.",
                    "Docker Desktop paused");
                return;
            }

            string reason = $"Can't connect to the engine of context \"{endpoint.ContextName}\".";
            MarkUnavailable(detail is null ? reason : $"{reason} {detail}");
            return;
        }

        IsDesktopPaused = false;
        UnavailableReason = "";
        _lastFailure = null;

        if (!IsEngineBusy)
            Engine = EngineState.Running;

        var exits = _groups.Apply(list);

        // Во время запуска/остановки самого Docker контейнеры «падают» все разом: это не авария
        if (!IsEngineBusy)
            _signals?.OnExits(exits);

        StatusText = $"{list.Count(c => c.State == "running")} running";
    }

    // ───────────── CPU и память ─────────────

    private async Task UpdateAllStatsAsync(CancellationToken ct)
    {
        var docker = _docker;

        if (!_statsActive || docker is null)
            return;

        var running = _groups.Running.ToList();
        await Task.WhenAll(running.Select(c => UpdateStatsAsync(c, docker, ct)));
    }

    private async Task UpdateStatsAsync(ContainerItem item, DockerClient docker, CancellationToken ct)
    {
        try
        {
            item.SetStats(await docker.GetStatsAsync(item.Id, ct));
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            // Включая отмену при смене context: клиент заменён, элемент скоро исчезнет из списка
            Log.Warn("Docker stats failed", ex, throttleKey: "docker-stats");
            item.ClearStats();
        }
    }
}
