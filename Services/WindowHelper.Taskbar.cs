using Microsoft.UI.Xaml;
using WinRT.Interop;

namespace DesktopIsland.Services;

public static partial class WindowHelper
{
    public static void SetVisible(Window window, bool visible) =>
        _ = ShowWindow(
            WindowNative.GetWindowHandle(window),
            visible ? SW_SHOWNOACTIVATE : SW_HIDE);

    /// <summary>
    /// Встраивает окно в панель задач и выставляет позицию. Вход в DIP.
    /// Высота равна высоте панели минус отступы, поэтому подстраивается под размер панели.
    /// Вызывается повторно по таймеру: возвращает окно наверх и чинит родителя.
    /// </summary>
    public static bool PlaceInTaskbar(
        Window window,
        double leftDip,
        double widthDip,
        double verticalMarginDip,
        bool show = false)
    {
        IntPtr hwnd = WindowNative.GetWindowHandle(window);
        IntPtr taskbar = FindWindow("Shell_TrayWnd", null);

        if (taskbar == IntPtr.Zero || !GetWindowRect(taskbar, out var rect))
            return false;

        int taskbarWidth = rect.Right - rect.Left;
        int taskbarHeight = rect.Bottom - rect.Top;

        // MVP: вертикальная панель (слева/справа) не поддерживается
        if (taskbarHeight > taskbarWidth)
            return false;

        uint flags = SWP_NOACTIVATE;

        if (GetParent(hwnd) != taskbar)
        {
            // Стиль меняем до SetParent: так требует документация SetParent
            int style = GetWindowLong(hwnd, GWL_STYLE);
            style &= ~(WS_POPUP | WS_CAPTION | WS_THICKFRAME);
            style |= WS_CHILD;
            _ = SetWindowLong(hwnd, GWL_STYLE, style);

            _ = SetParent(hwnd, taskbar);
            flags |= SWP_FRAMECHANGED;
        }

        if (show)
            flags |= SWP_SHOWWINDOW;

        uint dpi = GetDpiForWindow(taskbar);
        double scale = dpi == 0 ? 1.0 : dpi / 96.0;

        int margin = ToPx(verticalMarginDip, scale);

        // IntPtr.Zero = HWND_TOP: каждый вызов поднимает окно над содержимым панели
        return SetWindowPos(
            hwnd,
            IntPtr.Zero,
            ToPx(leftDip, scale),
            margin,
            ToPx(widthDip, scale),
            Math.Max(taskbarHeight - margin * 2, 1),
            flags);
    }

    public static bool IsAlive(IntPtr hwnd) => IsWindow(hwnd);

    public static IntPtr FindTaskbar() => FindWindow("Shell_TrayWnd", null);
}