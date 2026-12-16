using System.Collections.ObjectModel;
using System.Net;

namespace DesktopIsland.Extensions.Docker;

public sealed partial class Controller : ObservableBase, IDisposable
{
    private ILogger _log = NullLogger.Instance;
    private IExtensionHost? _host;
    public enum EngineState { Unknown, Unavailable, Starting, Running, Stopping }
    private EngineState _engineState = EngineState.Unknown;
    public bool IsEngineBusy => Engine is EngineState.Starting or EngineState.Stopping;
    public bool ShowStart => CanManageDesktop && Engine == EngineState.Unavailable && !IsDesktopPaused;
    public bool ShowStop => CanManageDesktop && Engine == EngineState.Running;
    public bool IsRunning => Engine == EngineState.Running;
    public bool IsUnavailable => Engine == EngineState.Unavailable;
    private CancellationTokenSource _cts = new();
    private bool _running;
    private bool _isCliMissing;

    /// <summary>docker CLI не найден. Это не состояние Engine: пока CLI нет, про Engine ничего не известно.</summary>
    public bool IsCliMissing
    {
        get => _isCliMissing;
        private set
        {
            if (SetProperty(ref _isCliMissing, value))
                UpdateAmbient();
        }
    }

    public EngineState Engine
    {
        get => _engineState;
        private set
        {
            if (!SetProperty(ref _engineState, value)) return;
            Log.Info($"Docker engine state: {value}");
            OnPropertyChanged(nameof(IsEngineBusy));
            OnPropertyChanged(nameof(ShowStart));
            OnPropertyChanged(nameof(IsRunning));
            OnPropertyChanged(nameof(IsUnavailable));
            OnPropertyChanged(nameof(ShowStop));
            UpdateAmbient();
        }
    }

    private bool _hasAmbient;

    /// <summary>
    /// Есть что показать в Dock: Engine работает, запускается или останавливается, либо Desktop на паузе.
    /// Unavailable и отсутствие CLI: нет. Unknown («Connecting…», смена context) прежнее значение не меняет.
    /// </summary>
    public bool HasAmbient => _hasAmbient;

    public event Action? AmbientChanged;

    private void UpdateAmbient()
    {
        bool? next =
            IsCliMissing ? false
            : IsDesktopPaused ? true
            : Engine switch
            {
                EngineState.Running or EngineState.Starting or EngineState.Stopping => true,
                EngineState.Unavailable => false,
                _ => null
            };

        if (next is { } value)
            SetAmbient(value);
    }

    private void SetAmbient(bool value)
    {
        if (_hasAmbient == value)
            return;

        _hasAmbient = value;
        AmbientChanged?.Invoke();
    }

    private static readonly TimeSpan ListInterval = TimeSpan.FromSeconds(3);
    private static readonly TimeSpan StatsInterval = TimeSpan.FromSeconds(3);

    // Context перечитывается не реже, чем раз в ContextTtl: `docker context update` не трогает config.json
    private static readonly TimeSpan ContextTtl = TimeSpan.FromSeconds(10);

    // После сбоя подключения к не-pipe context (ssh, tcp) не пытаемся снова сразу: каждая попытка запускает docker/ssh
    private static readonly TimeSpan RemoteRetry = TimeSpan.FromSeconds(15);
    private DateTime _retryAfter = DateTime.MinValue;

    // Подключение к Engine активного context. Меняется только в RefreshAsync (под _refreshGate),
    // поэтому опросы не гоняются друг с другом. Всё на UI-потоке.
    private readonly SemaphoreSlim _refreshGate = new(1, 1);
    private DockerEndpoint? _endpoint;
    private DockerClient? _docker;
    private DateTime _resolvedAt = DateTime.MinValue;
    private DateTime _configStamp;

    private CrashSignals? _signals;
    private string _statusText = "Connecting…";
    private string _unavailableReason = "";
    private string _contextName = "";
    private bool _statsActive;
    private string? _lastFailure;

    private readonly ContainerGroups _groups = new();
    public ObservableCollection<ProjectItem> Projects => _groups.Projects;

    public string StatusText
    {
        get => _statusText;
        private set => SetProperty(ref _statusText, value);
    }

    /// <summary>Почему Engine недоступен (показывается под заголовком панели).</summary>
    public string UnavailableReason
    {
        get => _unavailableReason;
        private set => SetProperty(ref _unavailableReason, value);
    }

    public string ContextName
    {
        get => _contextName;
        private set
        {
            if (SetProperty(ref _contextName, value))
            {
                if (value.Length > 0)
                    Log.Info($"Docker context: {value}");

                OnPropertyChanged(nameof(ContextTooltip));
            }
        }
    }

    private bool _canManageDesktop;

    /// <summary>
    /// Docker Desktop можно запускать и останавливать отсюда: активный endpoint принадлежит Desktop
    /// и команды `docker desktop` выполняются. Необязательная интеграция.
    /// </summary>
    public bool CanManageDesktop
    {
        get => _canManageDesktop;
        private set
        {
            if (!SetProperty(ref _canManageDesktop, value)) return;

            if (!value)
                IsDesktopPaused = false;

            OnPropertyChanged(nameof(ShowStart));
            OnPropertyChanged(nameof(ShowStop));
        }
    }

    // 503 может быть по разным причинам: CLI спрашиваем не чаще, чем раз в PauseCheckInterval
    private static readonly TimeSpan PauseCheckInterval = TimeSpan.FromSeconds(5);
    private DateTime _pauseCheckedAt = DateTime.MinValue;
    private bool _isDesktopPaused;

    /// <summary>
    /// Docker Desktop на паузе. `docker desktop start` её не снимает: возобновить можно только
    /// в самом Desktop (меню или Dashboard).
    /// </summary>
    public bool IsDesktopPaused
    {
        get => _isDesktopPaused;
        private set
        {
            if (!SetProperty(ref _isDesktopPaused, value))
                return;

            Log.Info(value ? "Docker Desktop paused" : "Docker Desktop no longer paused");

            OnPropertyChanged(nameof(ShowStart));
            UpdateAmbient();
        }
    }

    public string? ContextTooltip => ContextName.Length > 0 ? $"Context: {ContextName}" : null;

    private void Start()
    {
        if (_running) return;
        _running = true;

        _cts.Dispose();
        _cts = new CancellationTokenSource();
        _ = PollAsync(ListInterval, RefreshAsync, _cts.Token);
        _ = PollAsync(StatsInterval, UpdateAllStatsAsync, _cts.Token);
    }

    private void Stop()
    {
        if (!_running) return;
        _running = false;

        _cts.Cancel();

        ResetConnection();
        _groups.Apply([]);
        IsCliMissing = false;
        Engine = EngineState.Unknown;
        StatusText = "Connecting…";
        _signals?.Reset();      // _unseen = 0
    }

    private void OnEnabledChanged(bool enabled)
    {
        if (enabled) Start();
        else Stop();
    }

    public void Attach(IExtensionHost host)
    {
        _log = host.Log;
        _host = host;
        _signals = new CrashSignals(host);
        host.ExpandShowingChanged += OnExpandShowingChanged;
        host.EnabledChanged += OnEnabledChanged;

        if (host.IsEnabled)
            Start();
    }

    private void OnExpandShowingChanged(bool showing)
    {
        SetStatsActive(showing);

        if (showing)
            _signals?.Reset();
    }

    /// <summary>Expand открыт: собираем CPU и память. Закрыт: не нагружаем Docker.</summary>
    private void SetStatsActive(bool active)
    {
        _statsActive = active;
    }

    public void Dispose()
    {
        _host?.ExpandShowingChanged -= OnExpandShowingChanged;
        _host?.EnabledChanged -= OnEnabledChanged;

        _cts.Cancel();
        _docker?.Dispose();
        _cts.Dispose();
    }

    // ───────────── Подключение к Engine ─────────────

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
        _signals?.Reset();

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

    /// <summary>
    /// Desktop на паузе? Пока флаг стоит, CLI не запускается: снятие паузы заметит успешный запрос списка.
    /// </summary>
    private async Task<bool> CheckDesktopPausedAsync(ILogger log, CancellationToken ct)
    {
        if (IsDesktopPaused)
            return true;

        if (DateTime.UtcNow - _pauseCheckedAt < PauseCheckInterval)
            return false;

        _pauseCheckedAt = DateTime.UtcNow;

        string? status = await DockerCli.GetDesktopStatusAsync(_log, ct);
        return string.Equals(status, "paused", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>HttpClient оборачивает причину в несколько исключений: показываем самую глубокую.</summary>
    private static string InnermostMessage(Exception ex)
    {
        while (ex.InnerException is { } inner)
            ex = inner;

        return FirstLine(ex.Message);
    }

    // ───────────── Список контейнеров ─────────────

    /// <summary>tick сразу, затем каждые interval, пока не отменят.</summary>
    private async Task PollAsync(
        TimeSpan interval, Func<CancellationToken, Task> tick, CancellationToken ct)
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
                    _log.Error("Docker poll tick failed", ex, throttleKey: $"docker-poll:{tick.Method.Name}");
                }
            }
            while (await timer.WaitForNextTickAsync(ct));
        }
        catch (OperationCanceledException)
        {
            // расширение выключили
        }
    }

    private async Task UpdateAllStatsAsync(CancellationToken ct)
    {
        var docker = _docker;

        if (!_statsActive || docker is null)
            return;

        var running = _groups.Running.ToList();
        await Task.WhenAll(running.Select(c => UpdateStatsAsync(c, docker, ct)));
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
            _log.Warn("Docker context read failed", ex, throttleKey: "docker-context");

            // Активный context не прочитался: не подставляем никакой другой Engine
            CanManageDesktop = false;
            UseEndpoint(null);
            MarkUnavailable($"Couldn't read the active Docker context: {FirstLine(ex.Message)}");
            return;
        }

        UseEndpoint(endpoint);
        // Desktop-интеграция: только если активный Engine принадлежит Desktop и его команды работают
        CanManageDesktop = endpoint.IsDockerDesktop && await DockerCli.HasDesktopCliAsync(_log, ct);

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
                    _log.Warn($"Docker engine connection failed: {detail}", ex is HttpRequestException or IOException ? null : ex);
                }
            }
        }

        if (list is null)
        {
            // Клиент пересоздаётся при следующей попытке: после перезапуска Engine старое соединение недействительно
            DropClient();

            if (!endpoint.TryGetPipe(out _, out _))
                _retryAfter = DateTime.UtcNow + RemoteRetry;

            // 503 от Docker Desktop: возможно, Pause. Она не снимается `docker desktop start`
            IsDesktopPaused = CanManageDesktop
                && failure is HttpRequestException { StatusCode: HttpStatusCode.ServiceUnavailable }
                && await CheckDesktopPausedAsync(_log, ct);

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

    public async Task ToggleEngineAsync()
    {
        if (IsEngineBusy || !CanManageDesktop || IsDesktopPaused) return;

        bool start = Engine != EngineState.Running;
        Engine = start ? EngineState.Starting : EngineState.Stopping;
        StatusText = start ? "Starting Docker…" : "Stopping Docker…";

        try
        {
            await (start ? DockerCli.StartEngineAsync(_cts.Token) : DockerCli.StopEngineAsync(_cts.Token));
        }
        catch (OperationCanceledException)
        {
            return;
        }
        catch (Exception ex)
        {
            _log.Error("Docker Desktop start/stop failed", ex);
            StatusText = start ? "Couldn't start Docker" : "Couldn't stop Docker";
        }
        finally
        {
            Engine = EngineState.Unknown;
        }

        await RefreshAsync(_cts.Token);   // сразу выставит Running / Unavailable
    }

    // ───────────── CPU и память ─────────────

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
            _log.Warn("Docker stats failed", ex, throttleKey: "docker-stats");
            item.ClearStats();
        }
    }

    // ───────────── Управление ─────────────
    private Task StartOrStop(ContainerItem c, bool stop)
    {
        var docker = _docker ?? throw new InvalidOperationException("Docker engine is not connected");

        if (stop)
            _signals?.ExpectStop(c.Id);

        return stop ? docker.StopAsync(c.Id, _cts.Token) : docker.StartAsync(c.Id, _cts.Token);
    }

    public Task ToggleContainerAsync(ContainerItem item)
    {
        if (item.IsBusy)
            return Task.CompletedTask;

        bool stop = item.IsRunning;
        return RunActionAsync(item.Name, [item], null, () => StartOrStop(item, stop));
    }

    /// <summary>Если всё запущено, останавливает всё. Иначе запускает остановленные.</summary>
    public Task ToggleProjectAsync(ProjectItem project)
    {
        if (project.IsBusy)
            return Task.CompletedTask;

        // Compose идёт в тот же context, что и Engine API (контекст фиксируется на момент клика)
        if (_endpoint?.ContextName is not { } context)
            return Task.CompletedTask;

        bool stop = project.AllRunning;
        var targets = project.Containers.Where(c => c.IsRunning == stop).ToList();

        Func<Task> action;

        if (project.IsCompose)
        {
            // Остановки из приложения не должны считаться падениями
            if (stop)
            {
                foreach (var c in targets)
                    _signals?.ExpectStop(c.Id);
            }

            action = () => stop
                ? DockerCli.StopProjectAsync(project.Name, context, _cts.Token)
                : DockerCli.StartProjectAsync(project.Name, context, _cts.Token);
        }
        else
        {
            action = () => Task.WhenAll(targets.Select(c => StartOrStop(c, stop)));
        }

        return RunActionAsync(project.Name, targets, project, action);
    }

    /// <summary>Блокирует кнопки, выполняет действие над контейнерами, снимает блокировку и обновляет список.</summary>
    private async Task RunActionAsync(
        string name, List<ContainerItem> targets, ProjectItem? project, Func<Task> action)
    {
        project?.IsBusy = true;

        foreach (var target in targets)
            target.IsBusy = true;

        try
        {
            await action();
        }
        catch (OperationCanceledException) when (_cts.IsCancellationRequested)
        {
            return;     // расширение выключили; finally снимет IsBusy
        }
        catch (Exception ex)
        {
            // Включая отмену при смене context: действие шло на прежний Engine
            _log.Error("Docker action failed", ex);
        }
        finally
        {
            foreach (var target in targets)
                target.IsBusy = false;

            project?.IsBusy = false;
        }

        await RefreshAsync(_cts.Token);
        _signals?.Settled(targets.Select(t => t.Id));
    }
}
