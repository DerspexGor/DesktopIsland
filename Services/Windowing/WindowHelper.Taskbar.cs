using Microsoft.UI.Xaml;
using Microsoft.Win32;
using WinRT.Interop;

namespace DesktopIsland.Services;

/// <summary>С какой стороны панели задач стоит Dock.</summary>
public enum DockSide { Left, Right }

public static partial class WindowHelper
{
    // Кнопка Widgets в Windows 11 (замер 20.12.2026: сборка 26300, масштаб 100%, панель 48 DIP).
    // Start по центру: Widgets у левого края панели, занимает 10..54 DIP.
    private const double WidgetsEndWhenStartCenteredDip = 54;

    // Start слева: Widgets справа, 44 DIP кнопки плюс 12 DIP до трея (1519..1563 при левом крае трея 1575).
    private const double WidgetsSpanWhenStartLeftDip = 56;

    private const int Windows11Build = 22000;

    private const string ExplorerAdvancedSubKey =
        @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced";

    private readonly record struct DockLayout(DockSide Side, bool WidgetsShown);

    private static DockLayout? _lastLoggedLayout;

    public static void SetVisible(Window window, bool visible) =>
        _ = ShowWindow(
            WindowNative.GetWindowHandle(window),
            visible ? SW_SHOWNOACTIVATE : SW_HIDE);

    /// <summary>
    /// Сторона Dock: Start слева (или Windows 10), значит Dock справа у трея; Start по центру, значит Dock слева.
    /// Читается из реестра при каждом вызове: дёшево, и смена выравнивания подхватывается сама.
    /// </summary>
    public static DockSide GetDockSide() => GetDockLayout().Side;

    /// <summary>Кнопка Widgets включена, но UI Automation её не нашла: авто использует замеренную ширину.</summary>
    public static bool AreWidgetsUndetected() => GetDockLayout().WidgetsShown && _widgets is null;

    /// <summary>
    /// Встраивает окно в панель задач и выставляет позицию. Вход в DIP.
    /// Высота равна высоте панели минус отступы, поэтому подстраивается под размер панели.
    /// Позиция считается при каждом вызове: Dock плавает от неподвижного края (угол, Widgets, левый край трея)
    /// и подстраивается под смену выравнивания, включение Widgets и сдвиг значков в трее.
    /// Вызывается повторно по таймеру: возвращает окно наверх и чинит родителя.
    /// </summary>
    public static bool PlaceInTaskbar(
        Window window,
        DockSettings dock,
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
        bool parentChanged = GetParent(hwnd) != taskbar;

        if (parentChanged)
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

        double scale = GetScale(taskbar);

        int margin = ToPx(verticalMarginDip, scale);
        int width = ToPx(widthDip, scale);

        var layout = GetDockLayout();
        LogLayout(layout);

        // В ручном режиме Widgets не учитываются
        bool avoidWidgets = !dock.ManualPosition && layout.WidgetsShown;
        var widgets = avoidWidgets ? GetWidgetsBounds(taskbar) : null;
        int left;

        if (layout.Side == DockSide.Left)
        {
            if (dock.ManualPosition)
                left = ToPx(dock.ManualOffsetLeft, scale);
            else if (!avoidWidgets)
                left = ToPx(dock.AutoGap, scale);
            else if (widgets is not null)
                left = widgets.Right - rect.Left + ToPx(dock.AutoGap, scale);
            else
                left = ToPx(WidgetsEndWhenStartCenteredDip + dock.AutoGap, scale);
        }
        else
        {
            // Правым краем к трею: он динамический в обоих режимах
            int end = GetTrayLeft(taskbar, rect.Left, taskbarWidth);

            if (avoidWidgets)
                end = widgets is not null ? widgets.Left - rect.Left : end - ToPx(WidgetsSpanWhenStartLeftDip, scale);

            left = end - ToPx(dock.ManualPosition ? dock.ManualOffsetRight : dock.AutoGap, scale) - width;
        }

        // Переполнение панели (много значков, мало места) пока не учитывается: только не уходим за левый край
        left = Math.Max(left, 0);

        int height = Math.Max(taskbarHeight - margin * 2, 1);
        bool sameBounds = !parentChanged && IsAtTaskbarBounds(hwnd, taskbar, left, margin, width, height);
        bool visible = !show || IsWindowVisible(hwnd);

        if (sameBounds && visible && GetWindow(hwnd, GW_HWNDPREV) == IntPtr.Zero)
            return true;

        if (sameBounds)
            flags |= SWP_NOMOVE | SWP_NOSIZE;

        // IntPtr.Zero = HWND_TOP: retain z-order recovery without repeating move/resize.
        return SetWindowPos(
            hwnd,
            IntPtr.Zero,
            sameBounds ? 0 : left,
            sameBounds ? 0 : margin,
            sameBounds ? 0 : width,
            sameBounds ? 0 : height,
            flags);
    }

    private static bool IsAtTaskbarBounds(
        IntPtr hwnd, IntPtr taskbar, int left, int top, int width, int height)
    {
        if (!GetWindowRect(hwnd, out var current))
            return false;

        var clientOrigin = new POINT();
        if (!ClientToScreen(taskbar, ref clientOrigin))
            return false;

        return current.Left == clientOrigin.X + left
            && current.Top == clientOrigin.Y + top
            && current.Right - current.Left == width
            && current.Bottom - current.Top == height;
    }

    public static bool IsAlive(IntPtr hwnd) => IsWindow(hwnd);

    public static IntPtr FindTaskbar() => FindWindow("Shell_TrayWnd", null);

    /// <summary>
    /// Левый край трея (TrayNotifyWnd) в пикселях от левого края панели. Сдвигается, когда в трее
    /// появляются или пропадают значки. Окна нет или его размер неверен: правый край панели.
    /// </summary>
    private static int GetTrayLeft(IntPtr taskbar, int taskbarLeftPx, int taskbarWidthPx)
    {
        IntPtr tray = FindWindowEx(taskbar, IntPtr.Zero, "TrayNotifyWnd", null);

        if (tray != IntPtr.Zero && GetWindowRect(tray, out var r))
        {
            int left = r.Left - taskbarLeftPx;

            if (r.Right > r.Left && left > 0 && left < taskbarWidthPx)
                return left;
        }

        return taskbarWidthPx;
    }

    private static DockLayout GetDockLayout()
    {
        // Windows 10: Start всегда слева, кнопки Widgets нет
        if (Environment.OSVersion.Version.Build < Windows11Build)
            return new(DockSide.Right, WidgetsShown: false);

        // Нет значения: по умолчанию Start по центру, кнопка Widgets есть
        using var advanced = OpenExplorerAdvancedKey();
        bool startLeft = ReadExplorerDword(advanced, "TaskbarAl") == 0;
        bool widgets = ReadExplorerDword(advanced, "TaskbarDa") != 0;

        return new(startLeft ? DockSide.Right : DockSide.Left, widgets);
    }

    private static RegistryKey? OpenExplorerAdvancedKey()
    {
        try
        {
            return Registry.CurrentUser.OpenSubKey(ExplorerAdvancedSubKey);
        }
        catch (Exception)
        {
            return null;
        }
    }

    private static int? ReadExplorerDword(RegistryKey? key, string name)
    {
        try
        {
            return key?.GetValue(name) as int?;
        }
        catch (Exception)
        {
            return null;    // реестр недоступен: считаем, что значения нет
        }
    }

    private static void LogLayout(DockLayout layout)
    {
        if (_lastLoggedLayout == layout)
            return;

        _lastLoggedLayout = layout;
        _widgets = null;
        _widgetsReadAt = 0;
        AppLog.Info($"Dock layout: side {layout.Side}, Widgets {(layout.WidgetsShown ? "on" : "off")}");
    }

    /// <summary>Всё, от чего зависит позиция Dock. Изменилось хоть что-то: Dock пора переставить.</summary>
    public readonly record struct TaskbarStamp(
        DockSide Side, bool WidgetsShown,
        int Left, int Top, int Right, int Bottom,
        int TrayLeft, int WidgetsLeft, int WidgetsRight);

    /// <summary>Правый край окна в пикселях экрана. null: окна нет.</summary>
    public static int? GetRightEdge(IntPtr hwnd) =>
        GetWindowRect(hwnd, out var rect) ? rect.Right : null;

    /// <summary>Только чтение: реестр и два GetWindowRect. null: панель задач не найдена.</summary>
    public static TaskbarStamp? GetTaskbarStamp()
    {
        IntPtr taskbar = FindTaskbar();

        if (taskbar == IntPtr.Zero || !GetWindowRect(taskbar, out var rect))
            return null;

        var layout = GetDockLayout();

        var widgets = layout.WidgetsShown ? GetWidgetsBounds(taskbar) : null;

        return new TaskbarStamp(
            layout.Side, layout.WidgetsShown,
            rect.Left, rect.Top, rect.Right, rect.Bottom,
            GetTrayLeft(taskbar, rect.Left, rect.Right - rect.Left),
            widgets?.Left ?? 0, widgets?.Right ?? 0);
    }
}
