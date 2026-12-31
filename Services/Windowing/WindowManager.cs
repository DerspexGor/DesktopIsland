using DesktopIsland.UI;
using Microsoft.UI.Dispatching;
using WinRT.Interop;

namespace DesktopIsland.Services;

public sealed partial class WindowManager
{
    private static readonly TimeSpan AutoHideDelay = TimeSpan.FromMilliseconds(1500);
    private static readonly TimeSpan StartupGrace = TimeSpan.FromSeconds(5);

    private DispatcherQueueTimer? _watchdog;
    private DispatcherQueueTimer? _hideTimer;
    private DockWindow? _dockWindow;
    private ExpandWindow? _expandWindow;
    private SettingsWindow? _settingsWindow;
    private bool _isExpandVisible;
    private bool _placementFailing;

    public IntPtr SettingsWindowHandle { get; private set; }

    // Состояние Dock хранится раздельно:
    private bool _manualHidden;                 // пользователь нажал Hide в трее; приоритет над всем
    private bool _wantDock;                     // итог ручного состояния и автоматики: Dock должен быть на экране
    private bool _dockShown;                    // окно показано нами (AppWindow у встроенного окна недоступен)
    private DateTimeOffset _startupGraceUntil;  // до этого момента автоскрытие не срабатывает

    /// <summary>Ручное скрытие включено. Только оно определяет подпись пункта в трее.</summary>
    public bool IsManuallyHidden => _manualHidden;

    public event Action? ManualHiddenChanged;
    public event Action? ExpandStateChanged;
    public void NotifyExpandChanged() => ExpandStateChanged?.Invoke();

    private static bool AutoHideEnabled => App.Instance.Settings.Current.Dock.AutoHide;

    /// <summary>Есть что показывать: Ambient, Signal или открытый Expand (он продолжение Dock).</summary>
    private bool HasContent =>
        App.Instance.Ambient.Current is not null
        || App.Instance.Notifications.Current is not null
        || _isExpandVisible;

    public void Initialize()
    {
        var ui = DispatcherQueue.GetForCurrentThread();

        _hideTimer = ui.CreateTimer();
        _hideTimer.IsRepeating = false;
        _hideTimer.Tick += (_, _) => OnHideTimer();

        // Старт: Dock виден, пока расширения определяют своё состояние
        _startupGraceUntil = DateTimeOffset.UtcNow + StartupGrace;
        _wantDock = true;

        App.Instance.Ambient.Changed += Reconcile;
        App.Instance.Notifications.Changed += Reconcile;
        App.Instance.Settings.Changed += Reconcile;
        ExpandStateChanged += Reconcile;

        Reconcile();

        _watchdog = ui.CreateTimer();
        _watchdog.Interval = TimeSpan.FromMilliseconds(1500);
        _watchdog.Tick += (_, _) => WatchDock();
        _watchdog.Start();

        StartLayoutWatch(ui);
    }

    // ───────────── Dock ─────────────

    private static bool IsTaskbarVertical() =>
        WindowHelper.GetTaskbarEdge() is TaskbarEdge.Left or TaskbarEdge.Right;

    /// <summary>
    /// Единственное место, где решается, должен ли Dock быть на экране.
    /// Приоритет: ручное скрытие, затем AutoHide выключен, затем есть контент.
    /// Иначе: виден, ждём AutoHideDelay и скрываем. Уже скрытый автоматически Dock остаётся скрытым.
    /// </summary>
    private void Reconcile()
    {
        if (_manualHidden)
        {
            StopHideTimer();
            _wantDock = false;
        }
        else if (!AutoHideEnabled || HasContent)
        {
            StopHideTimer();
            _wantDock = true;
        }
        else if (_wantDock)
        {
            StartHideTimer();
        }

        ApplyDock();
    }

    private void StartHideTimer()
    {
        if (_hideTimer is null || _hideTimer.IsRunning)
            return;

        var delay = AutoHideDelay;
        var untilStartupEnds = _startupGraceUntil - DateTimeOffset.UtcNow;

        if (untilStartupEnds > delay)
            delay = untilStartupEnds;

        _hideTimer.Interval = delay;
        _hideTimer.Start();
    }

    private void StopHideTimer() => _hideTimer?.Stop();

    private void OnHideTimer()
    {
        _hideTimer?.Stop();

        // Контент появился или условия поменялись: Reconcile на эти события уже отработал
        if (_manualHidden || !AutoHideEnabled || HasContent)
            return;

        _wantDock = false;
        ApplyDock();
    }

    /// <summary>Приводит окно в соответствие с _wantDock. На боковой панели Dock не помещается и скрыт.</summary>
    private void ApplyDock()
    {
        bool show = _wantDock && !IsTaskbarVertical();

        if (show)
        {
            if (!_dockShown)
                ShowDockWindow();
        }
        else if (_dockShown)
        {
            HideDockWindow();
        }
    }

    private void ShowDockWindow()
    {
        // Explorer перезапущен: окно уничтожено вместе со старой панелью
        if (_dockWindow is not null && !WindowHelper.IsAlive(_dockWindow.Handle))
        {
            AppLog.Warn("Dock window lost (Explorer restart?), recreating", throttleKey: "dock-lost");

            if (WindowHelper.FindTaskbar() == IntPtr.Zero)
                return;     // Explorer ещё поднимается: WatchDock повторит

            var dead = _dockWindow;
            _dockWindow = null;
            dead.Retire();
        }

        if (_dockWindow is null)
        {
            // DockWindow сам встраивается в панель и показывается в конструкторе
            var window = new DockWindow();
            _dockWindow = window;

            window.Closed += (_, _) =>
            {
                if (!ReferenceEquals(_dockWindow, window))
                    return;

                _dockWindow = null;
                _dockShown = false;
                _wantDock = false;
            };
        }
        else
        {
            _dockWindow.PlaceInTaskbar(show: true);
        }

        _dockShown = true;
    }

    private void HideDockWindow()
    {
        if (_dockWindow is not null)
            WindowHelper.SetVisible(_dockWindow, false);

        _dockShown = false;
    }

    // Держим Dock на месте: наверху z-порядка и с правильным родителем.
    // Скрытый Dock (вручную или автоматически) не трогаем: PlaceInTaskbar(show: true) вернул бы его на экран.
    private void WatchDock()
    {
        if (!_wantDock)
            return;

        if (IsTaskbarVertical())
        {
            ApplyDock();    // скроет, если был показан
            return;
        }

        if (!_dockShown || _dockWindow is null || !WindowHelper.IsAlive(_dockWindow.Handle))
        {
            _dockShown = false;
            ApplyDock();    // вернулись на горизонтальную панель, окна нет или оно мертво (Explorer)
            return;
        }

        bool placed = _dockWindow.PlaceInTaskbar(show: true);

        if (!placed && !_placementFailing)
            AppLog.Warn("Dock placement in taskbar failed (taskbar not found or SetWindowPos failed)");
        else if (placed && _placementFailing)
            AppLog.Info("Dock placement recovered");

        _placementFailing = !placed;
    }

    /// <summary>Hide / Show в трее. Show снимает ручное скрытие и возвращает автоматику.</summary>
    public void ToggleDock()
    {
        _manualHidden = !_manualHidden;
        Reconcile();
        ManualHiddenChanged?.Invoke();
    }

    // ───────────── Expand ─────────────

    public void ShowExpand(string? extensionId = null)
    {
        // Expand продолжение Dock: скрытый Dock значит, что показывать нечего
        if (!_dockShown)
            return;

        var window = GetOrCreateExpandWindow();

        if (extensionId is not null)
            window.SelectExtension(extensionId);

        window.Reposition();
        WindowHelper.SetVisible(window, true);
        _isExpandVisible = true;
        ExpandStateChanged?.Invoke();

        window.Activate();
        WindowHelper.BringToForeground(window);
    }

    public void HideExpand()
    {
        if (_expandWindow is null || !_isExpandVisible)
            return;

        WindowHelper.SetVisible(_expandWindow, false);
        _isExpandVisible = false;
        ExpandStateChanged?.Invoke();
    }

    public bool IsExpandShowing(string extensionId) =>
        _isExpandVisible && _expandWindow?.SelectedExtensionId == extensionId;

    public void ToggleExpand()
    {
        if (_isExpandVisible)
            HideExpand();
        else
            ShowExpand();
    }

    private ExpandWindow GetOrCreateExpandWindow()
    {
        if (_expandWindow is null)
        {
            var window = new ExpandWindow();
            _expandWindow = window;

            window.Closed += (_, _) =>
            {
                if (ReferenceEquals(_expandWindow, window))
                {
                    _expandWindow = null;
                    _isExpandVisible = false;
                    ExpandStateChanged?.Invoke();
                }
            };
        }

        return _expandWindow;
    }

    // ───────────── Settings ─────────────

    public void ShowSettings(string? page = null)
    {
        if (_settingsWindow is null)
        {
            var window = new SettingsWindow();
            _settingsWindow = window;
            SettingsWindowHandle = WindowNative.GetWindowHandle(window);

            window.Closed += (_, _) =>
            {
                if (ReferenceEquals(_settingsWindow, window))
                    _settingsWindow = null;
            };
        }

        if (page is not null)
            _settingsWindow.Select(page);

        _settingsWindow.Activate();
        WindowHelper.BringToForeground(_settingsWindow);
    }

    // ───────────── Фокус ─────────────
    public bool IsIslandForeground() =>
        (_dockWindow is not null && WindowHelper.IsForeground(_dockWindow))
        || (_expandWindow is not null && WindowHelper.IsForeground(_expandWindow));

    /// <summary>
    /// Вызывается перед Exit(): останавливает таймеры и закрывает Expand и Settings.
    /// Dock не трогаем: его закрытие отменяется и на выход не влияет.
    /// </summary>
    public void Shutdown()
    {
        _watchdog?.Stop();
        _layoutWatch?.Stop();
        _hideTimer?.Stop();

        try { _expandWindow?.Close(); }
        catch (Exception ex) { AppLog.Warn("Expand window close failed on exit", ex); }

        try { _settingsWindow?.Close(); }
        catch (Exception ex) { AppLog.Warn("Settings window close failed on exit", ex); }
    }
}
