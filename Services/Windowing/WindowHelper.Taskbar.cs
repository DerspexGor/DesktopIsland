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

    private const string ExplorerAdvancedKey =
        @"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced";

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

    /// <summary>
    /// Встраивает окно в панель задач и выставляет позицию. Вход в DIP.
    /// Высота равна высоте панели минус отступы, поэтому подстраивается под размер панели.
    /// Позиция считается при каждом вызове: Dock плавает от неподвижного края (угол, Widgets, левый край трея)
    /// и подстраивается под смену выравнивания, включение Widgets и сдвиг значков в трее.
    /// Вызывается повторно по таймеру: возвращает окно наверх и чинит родителя.
    /// </summary>
    public static bool PlaceInTaskbar(
        Window window,
        double leftDip,
        double widthDip,
        double verticalMarginDip,
        double gapDip,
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

        double scale = GetScale(taskbar);

        int margin = ToPx(verticalMarginDip, scale);
        int width = ToPx(widthDip, scale);

        var layout = GetDockLayout();
        LogLayout(layout);

        int left;

        if (layout.Side == DockSide.Left)
        {
            // Start по центру: в углу, а при Widgets правее него
            left = ToPx(layout.WidgetsShown ? WidgetsEndWhenStartCenteredDip + gapDip : leftDip, scale);
        }
        else
        {
            // Start слева: правым краем к трею, а при Widgets левее него
            double reservedDip = (layout.WidgetsShown ? WidgetsSpanWhenStartLeftDip : 0) + gapDip;
            left = GetTrayLeft(taskbar, rect.Left, taskbarWidth) - ToPx(reservedDip, scale) - width;
        }

        // Переполнение панели (много значков, мало места) пока не учитывается: только не уходим за левый край
        left = Math.Max(left, 0);

        // IntPtr.Zero = HWND_TOP: каждый вызов поднимает окно над содержимым панели
        return SetWindowPos(
            hwnd,
            IntPtr.Zero,
            left,
            margin,
            width,
            Math.Max(taskbarHeight - margin * 2, 1),
            flags);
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
        bool startLeft = ReadExplorerDword("TaskbarAl") == 0;
        bool widgets = ReadExplorerDword("TaskbarDa") != 0;

        return new(startLeft ? DockSide.Right : DockSide.Left, widgets);
    }

    private static int? ReadExplorerDword(string name)
    {
        try
        {
            return Registry.GetValue(ExplorerAdvancedKey, name, null) as int?;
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
        AppLog.Info($"Dock layout: side {layout.Side}, Widgets {(layout.WidgetsShown ? "on" : "off")}");
    }

    /// <summary>Всё, от чего зависит позиция Dock. Изменилось хоть что-то: Dock пора переставить.</summary>
    public readonly record struct TaskbarStamp(
        DockSide Side, bool WidgetsShown,
        int Left, int Top, int Right, int Bottom,
        int TrayLeft);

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

        return new TaskbarStamp(
            layout.Side, layout.WidgetsShown,
            rect.Left, rect.Top, rect.Right, rect.Bottom,
            GetTrayLeft(taskbar, rect.Left, rect.Right - rect.Left));
    }
}
