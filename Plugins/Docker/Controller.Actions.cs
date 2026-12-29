namespace DesktopIsland.Extensions.Docker;

// Действия пользователя: контейнер, compose-проект, Docker Desktop.
// Публичные методы вызываются из async void обработчиков вью, поэтому исключения наружу не выпускают.
public sealed partial class Controller
{
    /// <summary>Токен текущего запуска. false: контроллер уже освобождён.</summary>
    private bool TryGetToken(out CancellationToken ct)
    {
        ct = default;

        if (IsDisposed)
            return false;

        ct = _cts.Token;
        return true;
    }

    public async Task ToggleEngineAsync()
    {
        if (IsEngineBusy || !CanManageDesktop || IsDesktopPaused || !TryGetToken(out var ct))
            return;

        bool start = Engine != EngineState.Running;
        Engine = start ? EngineState.Starting : EngineState.Stopping;
        StatusText = start ? "Starting Docker…" : "Stopping Docker…";

        try
        {
            await (start ? DockerCli.StartEngineAsync(ct) : DockerCli.StopEngineAsync(ct));
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            return;     // расширение выключили; finally сбросит состояние
        }
        catch (Exception ex)
        {
            Log.Error(start ? "Start Docker Desktop failed" : "Stop Docker Desktop failed", ex);
            StatusText = start ? "Couldn't start Docker" : "Couldn't stop Docker";
        }
        finally
        {
            Engine = EngineState.Unknown;
        }

        await RefreshAfterActionAsync(ct);   // сразу выставит Running / Unavailable
    }

    public Task ToggleContainerAsync(ContainerItem item)
    {
        if (item.IsBusy)
            return Task.CompletedTask;

        bool stop = item.IsRunning;

        return RunActionAsync(
            $"{(stop ? "Stop" : "Start")} container '{item.FullName}'",
            [item],
            project: null,
            ct => StartOrStopAsync(item, stop, ct));
    }

    public Task RestartContainerAsync(ContainerItem item)
    {
        if (item.IsBusy || !item.IsRunning)
            return Task.CompletedTask;

        return RunActionAsync(
            $"Restart container '{item.FullName}'",
            [item],
            project: null,
            ct =>
            {
                var docker = _docker ?? throw new InvalidOperationException("Docker engine is not connected");
                _signals?.ExpectStop(item.Id);     // остановка при перезапуске не авария
                return docker.RestartAsync(item.Id, ct);
            });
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
        string description = $"{(stop ? "Stop" : "Start")} project '{project.Name}'";

        Func<CancellationToken, Task> action;

        if (project.IsCompose)
        {
            // Остановки из приложения не должны считаться падениями
            if (stop)
            {
                foreach (var c in targets)
                    _signals?.ExpectStop(c.Id);
            }

            action = ct => stop
                ? DockerCli.StopProjectAsync(project.Name, context, ct)
                : DockerCli.StartProjectAsync(project.Name, context, ct);
        }
        else
        {
            action = ct => Task.WhenAll(targets.Select(c => StartOrStopAsync(c, stop, ct)));
        }

        return RunActionAsync(description, targets, project, action);
    }

    private Task StartOrStopAsync(ContainerItem c, bool stop, CancellationToken ct)
    {
        var docker = _docker ?? throw new InvalidOperationException("Docker engine is not connected");

        if (stop)
            _signals?.ExpectStop(c.Id);

        return stop ? docker.StopAsync(c.Id, ct) : docker.StartAsync(c.Id, ct);
    }

    /// <summary>
    /// Блокирует кнопки, выполняет действие над контейнерами, снимает блокировку и обновляет список.
    /// description попадает в лог ошибки: что именно не получилось.
    /// </summary>
    private async Task RunActionAsync(
        string description,
        List<ContainerItem> targets,
        ProjectItem? project,
        Func<CancellationToken, Task> action)
    {
        if (!TryGetToken(out var ct))
            return;

        project?.IsBusy = true;

        foreach (var target in targets)
            target.IsBusy = true;

        try
        {
            await action(ct);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            return;     // расширение выключили; finally снимет IsBusy
        }
        catch (Exception ex)
        {
            // Включая отмену при смене context: действие шло на прежний Engine
            Log.Error($"{description} failed", ex);
        }
        finally
        {
            foreach (var target in targets)
                target.IsBusy = false;

            project?.IsBusy = false;
        }

        await RefreshAfterActionAsync(ct);
        _signals?.Settled(targets.Select(t => t.Id));
    }

    /// <summary>Обновление списка после действия. Не бросает: вызывающие стоят под async void.</summary>
    private async Task RefreshAfterActionAsync(CancellationToken ct)
    {
        try
        {
            await RefreshAsync(ct);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            // расширение выключили
        }
        catch (Exception ex)
        {
            Log.Error("Docker refresh after action failed", ex, throttleKey: "refresh-after-action");
        }
    }
}
