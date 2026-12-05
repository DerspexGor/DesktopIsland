using System.Collections.ObjectModel;
using System.Diagnostics;

namespace DesktopIsland.Extensions.Docker;

public sealed partial class Controller : ObservableBase, IDisposable
{
    private IExtensionHost? _host;
    private INotificationSink? _notifications;
    public enum EngineState { Unknown, Stopped, Starting, Running, Stopping }
    private EngineState _engineState = EngineState.Unknown;
    public bool IsEngineBusy => Engine is EngineState.Starting or EngineState.Stopping;
    public bool ShowStart => Engine is EngineState.Stopped or EngineState.Unknown;
    public bool IsRunning => Engine == EngineState.Running;
    public bool IsStopped => Engine == EngineState.Stopped;
    private CancellationTokenSource _cts = new();
    private bool _running;

    public EngineState Engine
    {
        get => _engineState;
        private set
        {
            if (!SetProperty(ref _engineState, value)) return;
            OnPropertyChanged(nameof(IsEngineBusy));
            OnPropertyChanged(nameof(ShowStart));
            OnPropertyChanged(nameof(IsRunning));
            OnPropertyChanged(nameof(IsStopped));
        }
    }

    private static readonly TimeSpan ListInterval = TimeSpan.FromSeconds(3);
    private static readonly TimeSpan StatsInterval = TimeSpan.FromSeconds(3);

    private readonly DockerClient _docker = new();

    private CrashSignals? _signals;
    private string _statusText = "Connecting…";
    private bool _statsActive;

    private readonly ContainerGroups _groups = new();
    public ObservableCollection<ProjectItem> Projects => _groups.Projects;

    public string StatusText
    {
        get => _statusText;
        private set => SetProperty(ref _statusText, value);
    }

    private void Start()
    {
        if (_running) return;
        _running = true;

        _cts = new CancellationTokenSource();
        _ = PollListAsync(_cts.Token);
        _ = PollStatsAsync(_cts.Token);
    }

    private void Stop()
    {
        if (!_running) return;
        _running = false;

        _cts.Cancel();

        _groups.Apply([]);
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
        _host = host;
        _notifications = host.Notifications;       // поле больше не нужно, можно убрать вместе с ним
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

    public void SetStatsActive(bool active)
    {
        _statsActive = active;
    }

    public void Dispose()
    {
        _host?.ExpandShowingChanged -= OnExpandShowingChanged;
        _host?.EnabledChanged -= OnEnabledChanged;

        _cts.Cancel();
        _docker.Dispose();
        _cts.Dispose();
    }

    // ───────────── Список контейнеров ─────────────

    private async Task PollListAsync(CancellationToken ct)
    {
        try
        {
            using var timer = new PeriodicTimer(ListInterval);

            do
            {
                await RefreshAsync(ct);
            }
            while (await timer.WaitForNextTickAsync(ct));
        }
        catch (OperationCanceledException)
        {
            return;     // расширение выключили; finally всё равно снимет IsBusy
        }
    }

    private async Task RefreshAsync(CancellationToken ct)
    {
        List<ContainerInfo>? list = null;

        if (DockerClient.IsEngineAvailable())
        {
            try
            {
                list = await _docker.GetContainersAsync(ct);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"Docker: {ex.Message}");
            }
        }

        if (list is null)
        {
            // Docker недоступен. Во время запуска/остановки движка состояние не трогаем.
            if (IsEngineBusy)
                return;

            _groups.Apply([]);
            Engine = EngineState.Stopped;
            StatusText = "Docker not running";
            return;
        }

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
        if (IsEngineBusy) return;

        bool start = Engine != EngineState.Running;
        Engine = start ? EngineState.Starting : EngineState.Stopping;
        StatusText = start ? "Starting Docker…" : "Stopping Docker…";

        try
        {
            await (start ? DockerEngine.StartAsync(_cts.Token) : DockerEngine.StopAsync(_cts.Token));
        }
        catch (OperationCanceledException)
        {
            return;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            Debug.WriteLine($"Docker engine: {ex.Message}");
            StatusText = start ? "Couldn't start Docker" : "Couldn't stop Docker";
        }
        finally
        {
            Engine = EngineState.Unknown;
        }

        await RefreshAsync(_cts.Token);   // сразу выставит Running / Stopped
    }

    // ───────────── CPU и память ─────────────

    private async Task PollStatsAsync(CancellationToken ct)
    {
        try
        {
            using var timer = new PeriodicTimer(StatsInterval);
            
            while (await timer.WaitForNextTickAsync(ct))
            {
                if (!_statsActive)
                    continue;

                var running = _groups.Running.ToList();
                await Task.WhenAll(running.Select(c => UpdateStatsAsync(c, ct)));
            }
        }
        catch (OperationCanceledException)
        {
            return;     // расширение выключили; finally всё равно снимет IsBusy
        }
    }

    private async Task UpdateStatsAsync(ContainerItem item, CancellationToken ct)
    {
        try
        {
            item.SetStats(await _docker.GetStatsAsync(item.Id, ct));
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"Docker stats ({item.Name}): {ex.Message}");
            item.ClearStats();
        }
    }

    // ───────────── Управление ─────────────
    private Task StartOrStop(ContainerItem c, bool stop)
    {
        if (stop)
            _signals?.ExpectStop(c.Id);

        return stop ? _docker.StopAsync(c.Id, _cts.Token) : _docker.StartAsync(c.Id, _cts.Token);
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
                ? ComposeService.StopAsync(project.Name, _cts.Token)
                : ComposeService.StartAsync(project.Name, _cts.Token);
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
        catch (OperationCanceledException)
        {
            return;     // расширение выключили; finally снимет IsBusy
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"Docker action ({name}): {ex.Message}");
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