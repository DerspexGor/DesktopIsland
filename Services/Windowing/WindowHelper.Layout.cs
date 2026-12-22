using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using System.Runtime.InteropServices;
using Windows.Graphics;
using WinRT.Interop;

namespace DesktopIsland.Services;

public enum TaskbarEdge { Bottom, Top, Left, Right }

public static partial class WindowHelper
{
    private static double GetScale(IntPtr hwnd)
    {
        uint dpi = GetDpiForWindow(hwnd);
        return dpi == 0 ? 1.0 : dpi / 96.0;
    }

    private static double GetScale(Window window) => GetScale(WindowNative.GetWindowHandle(window));

    private static RectInt32 GetWorkArea(Window window) =>
        DisplayArea.GetFromWindowId(window.AppWindow.Id, DisplayAreaFallback.Primary).WorkArea;

    private static int ToPx(double dip, double scale) =>
        (int)Math.Round(dip * scale);

    // Позиционирование: вход в DIP, результат в пикселях.

    /// <summary>Нижний угол рабочей области: левый или правый, по стороне Dock.</summary>
    /// <summary>
    /// Низ (или верх, если панель сверху) рабочей области. Dock слева: левый угол.
    /// Dock справа: правый край по rightEdgePx, а без него правый угол.
    /// </summary>
    public static RectInt32 GetBottomRect(
        Window window,
        double widthDip,
        double heightDip,
        double marginDip,
        DockSide side,
        int? rightEdgePx = null,
        double bottomOffsetDip = 0)
    {
        double scale = GetScale(window);
        var area = GetWorkArea(window);

        int margin = ToPx(marginDip, scale);
        int offset = ToPx(bottomOffsetDip, scale);

        int width = Math.Min(ToPx(widthDip, scale), area.Width - margin * 2);
        int height = Math.Min(ToPx(heightDip, scale), area.Height - margin * 2 - offset);

        int y = GetTaskbarEdge() == TaskbarEdge.Top
            ? area.Y + margin
            : area.Y + area.Height - margin - offset - height;

        int minX = area.X + margin;
        int maxX = Math.Max(area.X + area.Width - margin - width, minX);

        int x = side == DockSide.Left ? minX
            : rightEdgePx is { } right ? Math.Clamp(right - width, minX, maxX)
            : maxX;

        return new RectInt32
        {
            X = x,
            Y = y,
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

    public static TaskbarEdge GetTaskbarEdge()
    {
        var data = new APPBARDATA { cbSize = (uint)Marshal.SizeOf<APPBARDATA>() };

        if (SHAppBarMessage(ABM_GETTASKBARPOS, ref data) == 0)
            return TaskbarEdge.Bottom;

        return data.uEdge switch
        {
            0 => TaskbarEdge.Left,
            1 => TaskbarEdge.Top,
            2 => TaskbarEdge.Right,
            _ => TaskbarEdge.Bottom
        };
    }

}
