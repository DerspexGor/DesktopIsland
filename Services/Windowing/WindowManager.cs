using DesktopIsland.UI;
using Microsoft.UI.Dispatching;

namespace DesktopIsland.Services;

public sealed partial class WindowManager
{
    private DispatcherQueueTimer? _watchdog;
    private DockWindow? _dockWindow;
    private ExpandWindow? _expandWindow;
    private SettingsWindow? _settingsWindow;
    private bool _isDockVisible;
    private bool _isExpandVisible;


    // AppWindow у встроенного в панель окна недоступен, поэтому видимость храним сами
    public bool IsDockVisible => _isDockVisible;

    public event Action? DockVisibilityChanged;
    public event Action? ExpandStateChanged;
    public void NotifyExpandChanged() => ExpandStateChanged?.Invoke();

    public void Initialize()
    {
        ShowDock();

        _watchdog = DispatcherQueue.GetForCurrentThread().CreateTimer();
        _watchdog.Interval = TimeSpan.FromMilliseconds(1500);
        _watchdog.Tick += (_, _) => WatchDock();
        _watchdog.Start();
    }

    // ───────────── Dock ─────────────

    private static bool IsTaskbarVertical() =>
        WindowHelper.GetTaskbarEdge() is TaskbarEdge.Left or TaskbarEdge.Right;

    public void ShowDock()
    {
        // Пользователь хочет Dock, но на боковой панели он не помещается: ждём, пока WatchDock вернёт его
        if (IsTaskbarVertical())
        {
            _isDockVisible = true;
            DockVisibilityChanged?.Invoke();
            return;
        }

        if (_dockWindow is null)
        {
            // DockWindow сам встраивается в панель и показывается в конструкторе
            var window = new DockWindow();
            _dockWindow = window;

            window.Closed += (_, _) =>
            {
                if (ReferenceEquals(_dockWindow, window))
                    _dockWindow = null;

                _isDockVisible = false;
                DockVisibilityChanged?.Invoke();
            };
        }
        else
        {
            WindowHelper.SetVisible(_dockWindow, true);
        }

        _isDockVisible = true;
        DockVisibilityChanged?.Invoke();
    }

    // Держим Dock на месте: наверху z-порядка и с правильным родителем.
    // Если Explorer перезапущен, панель задач пересоздана и дочернее окно уничтожено вместе со старой.
    private void WatchDock()
    {
        if (!_isDockVisible)
            return;

        if (IsTaskbarVertical())
        {
            if (_dockWindow is not null)
                WindowHelper.SetVisible(_dockWindow, false);
            return;
        }

        if (_dockWindow is null)
            ShowDock();                                 // вернулись на горизонтальную панель
        else if (WindowHelper.IsAlive(_dockWindow.Handle))
            _dockWindow.PlaceInTaskbar(show: true);     // show заодно возвращает скрытый на боковой панели Dock
        else
            RecoverDock(_dockWindow);
    }

    private void RecoverDock(DockWindow dead)
    {
        if (WindowHelper.FindTaskbar() == IntPtr.Zero)
            return; // Explorer ещё поднимается

        _dockWindow = null;
        dead.Retire();

        ShowDock();
    }

    public void HideDock()
    {
        if (_dockWindow is not null)
            WindowHelper.SetVisible(_dockWindow, false);

        _isDockVisible = false;
        DockVisibilityChanged?.Invoke();
    }

    public void ToggleDock()
    {
        if (_isDockVisible)
            HideDock();
        else
            ShowDock();
    }

    // ───────────── Expand ─────────────

    public void ShowExpand(string? extensionId = null)
    {
        var window = GetOrCreateExpandWindow();

        if (extensionId is not null)
            window.SelectExtension(extensionId);

        window.Reposition();
        WindowHelper.SetVisible(window, true);
        _isExpandVisible = true;
        ExpandStateChanged?.Invoke();

        window.Activate();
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

    public void ShowSettings()
    {
        if (_settingsWindow is null)
        {
            var window = new SettingsWindow();
            _settingsWindow = window;

            window.Closed += (_, _) =>
            {
                if (ReferenceEquals(_settingsWindow, window))
                    _settingsWindow = null;
            };
        }

        _settingsWindow.Activate();
    }

    // ───────────── Фокус ─────────────
    public bool IsIslandForeground() =>
        (_dockWindow is not null && WindowHelper.IsForeground(_dockWindow))
        || (_expandWindow is not null && WindowHelper.IsForeground(_expandWindow));
}
