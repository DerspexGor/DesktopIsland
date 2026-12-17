using System.Collections.ObjectModel;

namespace DesktopIsland.Extensions.Docker;

/// <summary>
/// Состояние Docker для UI и жизненный цикл расширения. Всё выполняется на UI-потоке.
/// Остальное в partial-файлах: Controller.Connection.cs (Engine, опрос списка, CPU и память),
/// Controller.Actions.cs (запуск и остановка контейнеров, проектов и Docker Desktop).
/// </summary>
public sealed partial class Controller : ExtensionController
{
    public enum EngineState { Unknown, Unavailable, Starting, Running, Stopping }

    private CrashSignals? _signals;
    private CancellationTokenSource _cts = new();
    private bool _running;

    private readonly ContainerGroups _groups = new();

    private EngineState _engineState = EngineState.Unknown;
    private bool _isCliMissing;
    private bool _canManageDesktop;
    private bool _isDesktopPaused;
    private bool _hasAmbient;
    private bool _statsActive;
    private string _statusText = "Connecting…";
    private string _unavailableReason = "";
    private string _contextName = "";

    public ObservableCollection<ProjectItem> Projects => _groups.Projects;

    // ───────────── Состояние для UI ─────────────

    public bool IsEngineBusy => Engine is EngineState.Starting or EngineState.Stopping;
    public bool ShowStart => CanManageDesktop && Engine == EngineState.Unavailable && !IsDesktopPaused;
    public bool ShowStop => CanManageDesktop && Engine == EngineState.Running;
    public bool IsRunning => Engine == EngineState.Running;
    public bool IsUnavailable => Engine == EngineState.Unavailable;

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
            if (!SetProperty(ref _engineState, value))
                return;

            Log.Info($"Engine state: {value}");
            OnPropertyChanged(nameof(IsEngineBusy));
            OnPropertyChanged(nameof(ShowStart));
            OnPropertyChanged(nameof(IsRunning));
            OnPropertyChanged(nameof(IsUnavailable));
            OnPropertyChanged(nameof(ShowStop));
            UpdateAmbient();
        }
    }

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
            if (!SetProperty(ref _contextName, value))
                return;

            if (value.Length > 0)
                Log.Info($"Context: {value}");

            OnPropertyChanged(nameof(ContextTooltip));
        }
    }

    public string? ContextTooltip => ContextName.Length > 0 ? $"Context: {ContextName}" : null;

    /// <summary>
    /// Docker Desktop можно запускать и останавливать отсюда: активный endpoint принадлежит Desktop
    /// и команды `docker desktop` выполняются. Необязательная интеграция.
    /// </summary>
    public bool CanManageDesktop
    {
        get => _canManageDesktop;
        private set
        {
            if (!SetProperty(ref _canManageDesktop, value))
                return;

            if (!value)
                IsDesktopPaused = false;

            OnPropertyChanged(nameof(ShowStart));
            OnPropertyChanged(nameof(ShowStop));
        }
    }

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

    // ───────────── Ambient ─────────────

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

    // ───────────── Жизненный цикл ─────────────

    protected override void OnAttached()
    {
        _signals = new CrashSignals(Host);
        Host.ExpandShowingChanged += OnExpandShowingChanged;
        Host.EnabledChanged += OnEnabledChanged;

        if (Host.IsEnabled)
            Start();
    }

    private void OnEnabledChanged(bool enabled)
    {
        if (enabled) Start();
        else Stop();
    }

    private void Start()
    {
        if (_running) return;
        _running = true;

        _cts.Dispose();
        _cts = new CancellationTokenSource();

        var ct = _cts.Token;
        _ = PollAsync("list", ListInterval, RefreshAsync, ct);
        _ = PollAsync("stats", StatsInterval, UpdateAllStatsAsync, ct);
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

        // Unknown прежнее значение Ambient не меняет, но после выключения показывать нечего:
        // иначе при повторном включении Dock некоторое время держал бы Docker с «Connecting…»
        SetAmbient(false);
        _signals?.Clear();
    }

    /// <summary>Expand открыт: собираем CPU и память. Закрыт: не нагружаем Docker.</summary>
    private void OnExpandShowingChanged(bool showing)
    {
        _statsActive = showing;

        if (showing)
            _signals?.Reset();
    }

    protected override void OnDispose()
    {
        _running = false;

        if (IsAttached)
        {
            Host.ExpandShowingChanged -= OnExpandShowingChanged;
            Host.EnabledChanged -= OnEnabledChanged;
        }

        _cts.Cancel();
        _docker?.Dispose();
        _cts.Dispose();
    }
}
