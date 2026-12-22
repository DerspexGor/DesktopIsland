using Microsoft.UI.Dispatching;

namespace DesktopIsland.Services;

// Быстрая реакция на смену раскладки панели задач (выравнивание Start, Widgets, значки в трее).
// Z-порядок и восстановление после перезапуска Explorer остаются на WatchDock.
public sealed partial class WindowManager
{
    private static readonly TimeSpan LayoutWatchInterval = TimeSpan.FromMilliseconds(250);

    private DispatcherQueueTimer? _layoutWatch;
    private WindowHelper.TaskbarStamp? _layoutStamp;

    private void StartLayoutWatch(DispatcherQueue ui)
    {
        _layoutWatch = ui.CreateTimer();
        _layoutWatch.Interval = LayoutWatchInterval;
        _layoutWatch.Tick += (_, _) => WatchLayout();
        _layoutWatch.Start();
    }

    /// <summary>Правый край Dock в пикселях экрана. null: Dock не показан.</summary>
    public int? GetDockRightEdge() =>
        _dockShown && _dockWindow is not null
            ? WindowHelper.GetRightEdge(_dockWindow.Handle)
            : null;

    private void WatchLayout()
    {
        // Скрытый Dock не трогаем: PlaceInTaskbar(show: true) вернул бы его на экран.
        // Мёртвое окно (перезапуск Explorer) восстанавливает WatchDock.
        if (!_wantDock || !_dockShown
            || _dockWindow is null || !WindowHelper.IsAlive(_dockWindow.Handle))
        {
            return;
        }

        var stamp = WindowHelper.GetTaskbarStamp();

        if (stamp is null || stamp == _layoutStamp || IsTaskbarVertical())
            return;

        // Не получилось встроить: stamp не запоминаем, повторим на следующем тике
        if (_dockWindow.PlaceInTaskbar(show: true))
            _layoutStamp = stamp;
    }
}
