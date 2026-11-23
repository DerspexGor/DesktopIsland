using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Xml.Linq;

namespace DesktopIsland.Extensions.Docker;

public sealed partial class Controller : ObservableBase, IDisposable
{
    public enum EngineState { Unknown, Stopped, Starting, Running, Stopping }

    private readonly DockerEngine _engine = new();
    private EngineState _engineState = EngineState.Unknown;

    public EngineState Engine
    {
        get => _engineState;
        private set
        {
            if (!SetProperty(ref _engineState, value)) return;
            OnPropertyChanged(nameof(IsEngineBusy));
            OnPropertyChanged(nameof(ShowStart));
            OnPropertyChanged(nameof(ShowStop));
            OnPropertyChanged(nameof(ShowList));
            OnPropertyChanged(nameof(ShowStopped));
        }
    }
    public bool IsEngineBusy => Engine is EngineState.Starting or EngineState.Stopping;
    public bool ShowStart => Engine is EngineState.Stopped or EngineState.Unknown;
    public bool ShowStop => Engine == EngineState.Running;
    public bool ShowList => Engine == EngineState.Running;
    public bool ShowStopped => Engine == EngineState.Stopped;

    private static readonly TimeSpan ListInterval = TimeSpan.FromSeconds(3);
    private static readonly TimeSpan StatsInterval = TimeSpan.FromSeconds(3);
    private const string OtherProject = "Other";
    private static readonly Comparison<ContainerItem> ByName =
        (a, b) => string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase);

    private readonly DockerClient _docker = new();
    private readonly CancellationTokenSource _cts = new();
    private readonly Dictionary<string, ContainerItem> _containers = [];
    private readonly Dictionary<string, ProjectItem> _projects = [];

    private string _statusText = "Connecting…";
    private bool _statsActive;

    public ObservableCollection<ProjectItem> Projects { get; } = [];

    public string StatusText
    {
        get => _statusText;
        private set => SetProperty(ref _statusText, value);
    }

    public Task InitializeAsync()
    {
        _ = PollListAsync(_cts.Token);
        _ = PollStatsAsync(_cts.Token);
        return Task.CompletedTask;
    }

    /// <summary>Expand открыт: собираем CPU и память. Закрыт: не нагружаем Docker.</summary>
    public void SetStatsActive(bool active) => _statsActive = active;

    public void Dispose()
    {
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
            // Расширение остановлено
        }
    }

    private async Task RefreshAsync(CancellationToken ct)
    {
        try
        {
            if (!DockerClient.IsEngineAvailable())
                throw new IOException("Docker pipe not found");

            var list = await _docker.GetContainersAsync(ct);

            if (!IsEngineBusy) 
                Engine = EngineState.Running;

            Apply(list);
            StatusText = $"{list.Count(c => c.State == "running")} running";
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"Docker: {ex.Message}");

            if (!IsEngineBusy) { 
                Apply([]);
                Engine = EngineState.Stopped;
                StatusText = "Docker not running";
            }
        }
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

    /// <summary>Приводит коллекции в соответствие со списком от Docker, не пересоздавая элементы.</summary>
    private void Apply(List<ContainerInfo> list)
    {
        var seen = new HashSet<string>();

        foreach (var info in list)
        {
            seen.Add(info.Id);

            if (!_containers.TryGetValue(info.Id, out var item))
            {
                item = new ContainerItem(info.Id);
                item.Update(info);                 // имя нужно до вставки: по нему сортируем
                _containers[info.Id] = item;
                InsertSorted(GetProject(info.Project ?? OtherProject).Containers, item, ByName);
            }
            else
            {
                item.Update(info);
            }
        }

        // Удалённые контейнеры и опустевшие группы
        foreach (string id in _containers.Keys.Where(id => !seen.Contains(id)).ToList())
        {
            var item = _containers[id];
            _containers.Remove(id);

            foreach (var project in Projects.ToList())
            {
                if (!project.Containers.Remove(item))
                    continue;

                if (project.Containers.Count == 0)
                {
                    Projects.Remove(project);
                    _projects.Remove(project.Name);
                }

                break;
            }
        }

        foreach (var project in Projects)
            project.NotifyChanged();
    }

    private ProjectItem GetProject(string name)
    {
        if (_projects.TryGetValue(name, out var project))
            return project;

        project = new ProjectItem(name);
        _projects[name] = project;

        InsertSorted(Projects, project, (a, b) =>
        {
            // "Other" всегда в конце
            bool aOther = a.Name == OtherProject, bOther = b.Name == OtherProject;
            if (aOther != bOther)
                return aOther ? 1 : -1;

            return string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase);
        });

        return project;
    }

    private static void InsertSorted<T>(ObservableCollection<T> list, T item, Comparison<T> compare)
    {
        int index = 0;

        while (index < list.Count && compare(list[index], item) <= 0)
            index++;

        list.Insert(index, item);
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

                var running = _containers.Values.Where(c => c.IsRunning).ToList();
                await Task.WhenAll(running.Select(c => UpdateStatsAsync(c, ct)));
            }
        }
        catch (OperationCanceledException)
        {
            // Расширение остановлено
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

    public async Task ToggleContainerAsync(ContainerItem item)
    {
        if (item.IsBusy)
            return;

        item.IsBusy = true;

        try
        {
            await (item.IsRunning
                ? _docker.StopAsync(item.Id, _cts.Token)
                : _docker.StartAsync(item.Id, _cts.Token));
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            Debug.WriteLine($"Docker action ({item.Name}): {ex.Message}");
        }
        finally
        {
            item.IsBusy = false;
        }

        await RefreshAsync(_cts.Token);
    }

    /// <summary>Если всё запущено, останавливает всё. Иначе запускает остановленные.</summary>
    public async Task ToggleProjectAsync(ProjectItem project)
    {
        if (project.IsBusy)
            return;

        bool stop = project.AllRunning;
        var targets = project.Containers.Where(c => c.IsRunning == stop).ToList();

        project.IsBusy = true;
        foreach (var target in targets)
            target.IsBusy = true;

        try
        {
            await Task.WhenAll(targets.Select(c => stop
                ? _docker.StopAsync(c.Id, _cts.Token)
                : _docker.StartAsync(c.Id, _cts.Token)));
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            Debug.WriteLine($"Docker group action ({project.Name}): {ex.Message}");
        }
        finally
        {
            foreach (var target in targets)
                target.IsBusy = false;

            project.IsBusy = false;
        }

        await RefreshAsync(_cts.Token);
    }
}