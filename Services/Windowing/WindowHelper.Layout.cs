using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Windows.Graphics;
using WinRT.Interop;

namespace DesktopIsland.Services;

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