using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using System.Runtime.InteropServices;
using Windows.Graphics;
using WinRT.Interop;

namespace DesktopIsland.Services;

public static partial class WindowHelper
{
    private const int GWL_EXSTYLE = -20;
    private const int WS_EX_TOOLWINDOW = 0x00000080;

    private const uint SWP_NOSIZE = 0x0001;
    private const uint SWP_NOMOVE = 0x0002;
    private const uint SWP_NOZORDER = 0x0004;
    private const uint SWP_FRAMECHANGED = 0x0020;

    [LibraryImport("user32.dll", EntryPoint = "GetWindowLongW")]
    private static partial int GetWindowLong(IntPtr hWnd, int nIndex);

    [LibraryImport("user32.dll", EntryPoint = "SetWindowLongW")]
    private static partial int SetWindowLong(IntPtr hWnd, int nIndex, int dwNewLong);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SetWindowPos(
        IntPtr hWnd, IntPtr hWndInsertAfter,
        int x, int y, int cx, int cy, uint uFlags);

    [LibraryImport("user32.dll")]
    private static partial uint GetDpiForWindow(IntPtr hWnd);

    private const int GWL_STYLE = -16;
    private const int WS_POPUP = unchecked((int)0x80000000);
    private const int WS_CHILD = 0x40000000;
    private const int WS_CAPTION = 0x00C00000;
    private const int WS_THICKFRAME = 0x00040000;
    private const uint SWP_SHOWWINDOW = 0x0040;

    [LibraryImport("user32.dll", EntryPoint = "FindWindowW", StringMarshalling = StringMarshalling.Utf16)]
    private static partial IntPtr FindWindow(string lpClassName, string? lpWindowName);

    [LibraryImport("user32.dll")]
    private static partial IntPtr SetParent(IntPtr hWndChild, IntPtr hWndNewParent);

    private const uint SWP_NOACTIVATE = 0x0010;

    [StructLayout(LayoutKind.Sequential)]
    private struct RECT
    {
        public int Left, Top, Right, Bottom;
    }

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetWindowRect(IntPtr hWnd, out RECT rect);

    [LibraryImport("user32.dll")]
    private static partial IntPtr GetParent(IntPtr hWnd);

    private const int SW_HIDE = 0;
    private const int SW_SHOWNOACTIVATE = 4;

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool ShowWindow(IntPtr hWnd, int nCmdShow);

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

    // ───────────── Overlay ─────────────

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

    // ───────────── DPI / область ─────────────

    public static double GetScale(Window window)
    {
        uint dpi = GetDpiForWindow(WindowNative.GetWindowHandle(window));
        return dpi == 0 ? 1.0 : dpi / 96.0;
    }

    private static RectInt32 GetWorkArea(Window window) =>
        DisplayArea.GetFromWindowId(window.AppWindow.Id, DisplayAreaFallback.Primary).WorkArea;

    private static int ToPx(double dip, double scale) =>
        (int)Math.Round(dip * scale);

    // ───────────── Позиционирование (вход в DIP, результат в пикселях) ─────────────

    /// <summary>Левый нижний угол рабочей области.</summary>
    public static RectInt32 GetBottomLeftRect(
        Window window,
        double widthDip,
        double heightDip,
        double marginDip,
        double bottomOffsetDip = 0)
    {
        double scale = GetScale(window);
        var area = GetWorkArea(window);

        int margin = ToPx(marginDip, scale);
        int offset = ToPx(bottomOffsetDip, scale);

        int width = Math.Min(ToPx(widthDip, scale), area.Width - margin * 2);
        int height = Math.Min(ToPx(heightDip, scale), area.Height - margin * 2 - offset);

        return new RectInt32
        {
            X = area.X + margin,
            Y = area.Y + area.Height - margin - offset - height,
            Width = Math.Max(width, 1),
            Height = Math.Max(height, 1)
        };
    }

    /// <summary>Центр рабочей области.</summary>
    public static RectInt32 GetCenteredRect(Window window, double widthDip, double heightDip)
    {
        double scale = GetScale(window);
        var area = GetWorkArea(window);

        int width = Math.Min(ToPx(widthDip, scale), area.Width);
        int height = Math.Min(ToPx(heightDip, scale), area.Height);

        return new RectInt32
        {
            X = area.X + (area.Width - width) / 2,
            Y = area.Y + (area.Height - height) / 2,
            Width = width,
            Height = height
        };
    }
}