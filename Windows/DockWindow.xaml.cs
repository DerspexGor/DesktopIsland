using DesktopIsland.Services;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using WinUIEx;

namespace DesktopIsland.Windows;

public sealed partial class DockWindow : Window
{
    private readonly DispatcherQueueTimer _timer;

    public DockWindow()
    {
        InitializeComponent();

        AppWindow.Closing += (_, args) => args.Cancel = true; // окно только скрывается

        DockContent.Content = App.Instance.Extensions.FirstOrDefault()?.CreateDockView();
        SystemBackdrop = new TransparentTintBackdrop();

        // Порядок как в проверенном тесте: сначала Activate, потом встраивание
        Activate();
        PlaceInTaskbar(show: true);

        // Держим окно на месте: наверху z-порядка и с правильным родителем
        _timer = DispatcherQueue.CreateTimer();
        _timer.Interval = TimeSpan.FromMilliseconds(1500);
        _timer.Tick += (_, _) => PlaceInTaskbar();
        _timer.Start();
    }

    private void PlaceInTaskbar(bool show = false) =>
        WindowHelper.PlaceInTaskbar(
            this,
            IslandLayout.WidgetLeft,
            IslandLayout.WidgetWidth,
            IslandLayout.WidgetVerticalMargin,
            show);

    // Клик по виджету раскрывает остров, но не по кнопкам внутри него
    private void OnDockTapped(object sender, TappedRoutedEventArgs e)
    {
        var element = e.OriginalSource as DependencyObject;

        while (element is not null && !ReferenceEquals(element, sender))
        {
            if (element is ButtonBase)
                return;

            element = VisualTreeHelper.GetParent(element);
        }

        App.Instance.WindowManager.ToggleExpand();
    }
}