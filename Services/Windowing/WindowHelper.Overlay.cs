using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using WinRT.Interop;

namespace DesktopIsland.Services;

public static partial class WindowHelper
{
    /// <summary>
    /// Окно-оверлей: поверх всех, без заголовка, не в панели задач.
    /// НЕ МЕНЯТЬ: SetBorderAndTitleBar(true, false) без DWM-атрибутов
    /// (BORDER_COLOR / CORNER_PREFERENCE) и без SetBorderAndTitleBar(false, false).
    /// Эти варианты давали белую квадратную рамку вокруг окна.
    /// </summary>
    public static void ConfigureOverlay(Window window)
    {
        var presenter = OverlappedPresenter.Create();

        presenter.SetBorderAndTitleBar(true, false);
        presenter.IsResizable = false;
        presenter.IsMaximizable = false;
        presenter.IsMinimizable = false;
        presenter.IsAlwaysOnTop = true;

        window.AppWindow.SetPresenter(presenter);

        IntPtr hwnd = WindowNative.GetWindowHandle(window);

        // Скрыть из Alt+Tab и панели задач
        int exStyle = GetWindowLong(hwnd, GWL_EXSTYLE);
        _ = SetWindowLong(hwnd, GWL_EXSTYLE, exStyle | WS_EX_TOOLWINDOW);

        _ = SetWindowPos(
            hwnd, IntPtr.Zero, 0, 0, 0, 0,
            SWP_NOMOVE | SWP_NOSIZE | SWP_NOZORDER | SWP_FRAMECHANGED);
    }

    /// <summary>Окно сейчас на переднем плане.</summary>
    public static bool IsForeground(Window window) =>
        GetForegroundWindow() == WindowNative.GetWindowHandle(window);
    public static void BringToForeground(Window window) =>
    _ = SetForegroundWindow(WindowNative.GetWindowHandle(window));
}
