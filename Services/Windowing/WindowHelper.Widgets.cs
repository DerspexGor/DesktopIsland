using Interop.UIAutomationClient;

namespace DesktopIsland.Services;

public static partial class WindowHelper
{
    private const int UiaAutomationIdProperty = 30011;

    private sealed record WidgetsBounds(int Left, int Right);

    private static volatile WidgetsBounds? _widgets;
    private static long _widgetsReadAt;
    private static int _widgetsReading;

    /// <summary>Границы кнопки Widgets в пикселях экрана. Читаются в фоне: UIA нельзя ждать на UI-потоке.</summary>
    private static WidgetsBounds? GetWidgetsBounds(IntPtr taskbar)
    {
        if (Environment.TickCount64 - _widgetsReadAt > 2000
            && Interlocked.Exchange(ref _widgetsReading, 1) == 0)
        {
            _widgetsReadAt = Environment.TickCount64;

            _ = Task.Run(() =>
            {
                try
                {
                    var uia = new CUIAutomation();
                    var button = uia.ElementFromHandle(taskbar).FindFirst(
                        TreeScope.TreeScope_Descendants,
                        uia.CreatePropertyCondition(UiaAutomationIdProperty, "WidgetsButton"));

                    var r = button?.CurrentBoundingRectangle;
                    var next = r is { } b && b.right > b.left ? new WidgetsBounds(b.left, b.right) : null;

                    if (next != _widgets)
                        AppLog.Info($"Widgets bounds: {next?.ToString() ?? "not found"}");

                    _widgets = next;
                }
                catch (Exception ex)
                {
                    AppLog.Warn("Widgets bounds read failed", ex, throttleKey: "widgets-uia");
                    _widgets = null;
                }
                finally
                {
                    Interlocked.Exchange(ref _widgetsReading, 0);
                }
            });
        }

        return _widgets;
    }
}
