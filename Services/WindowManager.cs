using DesktopIsland.Windows;
using Microsoft.UI.Xaml;
using System.Runtime.InteropServices;
using WinRT.Interop;

namespace DesktopIsland.Services;

public sealed partial class WindowManager
{
    private DockWindow? _dockWindow;
    private ExpandWindow? _expandWindow;
    private SettingsWindow? _settingsWindow;
    private bool _isDockVisible;


    // AppWindow у встроенного в панель окна недоступен, поэтому видимость храним сами
    public bool IsDockVisible => _isDockVisible;

    public event Action? DockVisibilityChanged;

    public void Initialize() => ShowDock();

    // ───────────── Dock ─────────────

    public void ShowDock()
    {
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

    public void HideDock()
    {
        if (_dockWindow is null)
            return;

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

        window.Activate();
    }

    public bool IsExpandShowing(string extensionId) => 
        _expandWindow?.SelectedExtensionId == extensionId;

    public void ToggleExpand()
    {
        if (_expandWindow is not null)
            _expandWindow.Close();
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
                    _expandWindow = null;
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

    [LibraryImport("user32.dll")]
    private static partial IntPtr GetForegroundWindow();

    public bool IsIslandForeground()
    {
        IntPtr foreground = GetForegroundWindow();

        return IsForeground(_dockWindow, foreground)
            || IsForeground(_expandWindow, foreground);
    }

    private static bool IsForeground(Window? window, IntPtr foreground) =>
        window is not null && WindowNative.GetWindowHandle(window) == foreground;
}