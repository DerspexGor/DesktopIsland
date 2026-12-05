using DesktopIsland.Services;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Animation;
using WinRT.Interop;
using WinUIEx;

namespace DesktopIsland.Windows;

public sealed partial class DockWindow : Window
{
    public IntPtr Handle { get; }
    private readonly DispatcherQueueTimer _timer;
    private readonly NotificationHub _hub = App.Instance.Notifications;
    private Storyboard? _hoverStoryboard;

    public DockWindow()
    {
        InitializeComponent();
        Handle = WindowNative.GetWindowHandle(this);

        AppWindow.Closing += (_, args) => args.Cancel = true; // окно только скрывается

        DockContent.Content = App.Instance.AmbientExtension?.CreateDockView();
        _hub.Changed += OnSignalsChanged;
        Closed += (_, _) => _hub.Changed -= OnSignalsChanged;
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
            IslandLayout.DockLeft,
            IslandLayout.DockWidth,
            IslandLayout.DockVerticalMargin,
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

        if (_hub.Current?.OnClick is { } click)
            click();
        else
            App.Instance.WindowManager.ToggleExpand();
    }

    private void OnSignalsChanged()
    {
        var n = _hub.Current;
        bool has = n is not null;

        SignalPanel.Visibility = has ? Visibility.Visible : Visibility.Collapsed;
        DockContent.Visibility = has ? Visibility.Collapsed : Visibility.Visible;

        if (n is null)
            return;

        bool hasImage = n.Image is not null;

        SignalIcon.Glyph = n.Glyph;
        SignalIcon.Visibility = hasImage ? Visibility.Collapsed : Visibility.Visible;
        SignalCoverBox.Visibility = hasImage ? Visibility.Visible : Visibility.Collapsed;
        SignalCoverBox.Background = hasImage
            ? new ImageBrush { ImageSource = n.Image, Stretch = Stretch.UniformToFill }
            : null;

        SignalTitle.Text = n.Title;
        SignalSubtitle.Text = n.Subtitle ?? "";
        SignalSubtitle.Visibility = string.IsNullOrEmpty(n.Subtitle)
            ? Visibility.Collapsed : Visibility.Visible;

        SignalProgress.Visibility = n.Progress is null ? Visibility.Collapsed : Visibility.Visible;
        SignalProgress.Value = n.Progress ?? 0;

        ExtraBadge.Visibility = _hub.ExtraCount > 0 ? Visibility.Visible : Visibility.Collapsed;
        ExtraText.Text = $"+{_hub.ExtraCount}";
    }

    private void AnimateHover(double opacity)
    {
        _hoverStoryboard?.Stop();

        var animation = new DoubleAnimation
        {
            To = opacity,
            Duration = TimeSpan.FromMilliseconds(180),
            EnableDependentAnimation = true
        };

        Storyboard.SetTarget(animation, HoverBackground);
        Storyboard.SetTargetProperty(animation, "Opacity");

        _hoverStoryboard = new Storyboard();
        _hoverStoryboard.Children.Add(animation);
        _hoverStoryboard.Begin();
    }

    private void OnDockPointerEntered(object sender, PointerRoutedEventArgs e)
    {
        AnimateHover(1);
        _hub.Pause();
    }

    private void OnDockPointerExited(object sender, PointerRoutedEventArgs e)
    {
        AnimateHover(0);
        _hub.Resume();
    }

    /// <summary>Окно уничтожено снаружи (например, перезапуск Explorer): отписаться и остановить таймер.</summary>
    public void Retire()
    {
        _timer.Stop();
        _hub.Changed -= OnSignalsChanged;
        DockContent.Content = null;
    }
}