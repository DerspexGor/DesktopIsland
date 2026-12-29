using DesktopIsland.Extensions;
using DesktopIsland.Services;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Animation;
using WinRT.Interop;
using WinUIEx;

namespace DesktopIsland.UI;

public sealed partial class DockWindow : Window
{
    private readonly NotificationHub _hub = App.Instance.Notifications;
    private Storyboard? _hoverStoryboard;
    private readonly Dictionary<IExtension, FrameworkElement> _dockViews = [];
    private bool _compact;
    private bool _detached;

    public IntPtr Handle { get; }

    public DockWindow()
    {
        InitializeComponent();

        Handle = WindowNative.GetWindowHandle(this);

        AppWindow.Closing += (_, args) => args.Cancel = true;

        // Track actual Dock height.
        DockRoot.SizeChanged += OnDockSizeChanged;

        ApplyAmbient();

        App.Instance.Ambient.Changed += ApplyAmbient;
        App.Instance.Settings.Changed += ApplyAmbient;
        App.Instance.Settings.Changed += Reposition;
        _hub.Changed += OnSignalsChanged;

        Closed += (_, _) => Detach();

        // Диагностика Windows 10: DI_DOCK=nobackdrop / noembed
        string diag = Environment.GetEnvironmentVariable("DI_DOCK") ?? "";

        AppLog.Info("Dock: backdrop");
        if (!diag.Contains("nobackdrop"))
            SystemBackdrop = new TransparentTintBackdrop();

        // Activate before embedding into taskbar.
        AppLog.Info("Dock: activate");
        Activate();

        AppLog.Info("Dock: embed");
        PlaceInTaskbar(show: true);
        AppLog.Info("Dock: ready");
    }

    private void ApplyAmbient()
    {
        var ambient = App.Instance.Ambient.Current;

        // Автоскрытие: Ambient пропал, Dock скоро скроется. На это время остаётся прежний вид, а не пустое окно.
        // Без Ambient и без прежнего вида (старт) показывается заглушка.
        if (ambient is null
            && App.Instance.Settings.Current.Dock.AutoHide
            && DockContent.Content is not null)
        {
            return;
        }

        // Один View на расширение: переключение Music ↔ Docker не пересоздаёт его каждый раз
        FrameworkElement? view = null;

        if (ambient is not null && !_dockViews.TryGetValue(ambient, out view))
        {
            view = TryCreateDockView(ambient);

            if (view is not null)
                _dockViews[ambient] = view;
        }

        SetDockContent(view);
        IdlePlaceholder.Visibility = view is null ? Visibility.Visible : Visibility.Collapsed;
    }

    private FrameworkElement? TryCreateDockView(IExtension extension)
    {
        try
        {
            return extension.CreateDockView();
        }
        catch (Exception ex)
        {
            // Runtime откладывает Changed: пересчёт Ambient произойдёт после выхода из текущего обработчика
            App.Instance.MarkFailed(extension, "CreateDockView", ex);
            return null;
        }
    }

    /// <summary>
    /// Embeds Dock into taskbar and raises its z-order.
    /// Periodically called by WindowManager.
    /// </summary>
    public bool PlaceInTaskbar(bool show = false)
    {
        if (Environment.GetEnvironmentVariable("DI_DOCK")?.Contains("noembed") == true)
            return true;

        return WindowHelper.PlaceInTaskbar(
            this,
            App.Instance.Settings.Current.Dock,
            IslandLayout.DockWidth,
            IslandLayout.DockVerticalMargin,
            show);
    }

    /// <summary>Настройки положения применяются сразу. Скрытый Dock остаётся скрытым.</summary>
    private void Reposition() => PlaceInTaskbar();

    // --------------------------------------------------
    // Adaptive layout
    // --------------------------------------------------

    private void OnDockSizeChanged(object sender, SizeChangedEventArgs e)
    {
        bool compact = e.NewSize.Height < IslandLayout.DockCompactHeight;

        if (_compact == compact)
            return;

        _compact = compact;
        ApplyLayoutMode();
    }

    private void ApplyLayoutMode()
    {
        ApplyAmbientLayout();
        ApplySignalLayout();
    }

    private void ApplyAmbientLayout()
    {
        if (DockContent.Content is not Control view)
            return;

        VisualStateManager.GoToState(
            view,
            _compact ? "Compact" : "Normal",
            false);
    }

    private void ApplySignalLayout()
    {
        double coverSize = _compact ? 20 : 32;

        SignalCoverBox.Width = coverSize;
        SignalCoverBox.Height = coverSize;

        var n = _hub.Current;

        SignalSubtitle.Visibility =
            _compact || string.IsNullOrEmpty(n?.Subtitle)
                ? Visibility.Collapsed
                : Visibility.Visible;

        SignalProgress.Visibility =
            _compact || n?.Progress is null
                ? Visibility.Collapsed
                : Visibility.Visible;
    }

    // --------------------------------------------------
    // Ambient content
    // --------------------------------------------------

    private void SetDockContent(UIElement? content)
    {
        if (DockContent.Content is FrameworkElement previous)
            previous.Loaded -= OnDockContentLoaded;

        DockContent.Content = content;

        if (content is FrameworkElement current)
            current.Loaded += OnDockContentLoaded;

        ApplyLayoutMode();
    }

    private void OnDockContentLoaded(object sender, RoutedEventArgs e)
    {
        ApplyLayoutMode();
    }

    // --------------------------------------------------
    // Dock interaction
    // --------------------------------------------------

    private void OnDockTapped(object sender, TappedRoutedEventArgs e)
    {
        if (VisualTreeUtil.HasAncestor(
            e.OriginalSource as DependencyObject,
            el => el is ButtonBase,
            stop: sender as DependencyObject))
        {
            return;
        }

        if (_hub.Current?.OnClick is { } click)
            click();
        else
            App.Instance.WindowManager.ToggleExpand();
    }

    // --------------------------------------------------
    // Signals
    // --------------------------------------------------

    private void OnSignalsChanged()
    {
        var n = _hub.Current;
        bool has = n is not null;

        SignalPanel.Visibility = has
            ? Visibility.Visible
            : Visibility.Collapsed;

        AmbientHost.Visibility = has
            ? Visibility.Collapsed
            : Visibility.Visible;

        if (n is null)
        {
            ApplySignalLayout();
            return;
        }

        bool hasImage = n.Image is not null;

        SignalIcon.Glyph = n.Glyph;

        SignalIcon.Visibility = hasImage
            ? Visibility.Collapsed
            : Visibility.Visible;

        SignalCoverBox.Visibility = hasImage
            ? Visibility.Visible
            : Visibility.Collapsed;

        SignalCoverBox.Background = hasImage
            ? new ImageBrush
            {
                ImageSource = n.Image,
                Stretch = Stretch.UniformToFill
            }
            : null;

        SignalTitle.Text = n.Title;
        SignalSubtitle.Text = n.Subtitle ?? "";

        SignalProgress.Value = n.Progress ?? 0;

        ExtraBadge.Visibility = _hub.ExtraCount > 0
            ? Visibility.Visible
            : Visibility.Collapsed;

        ExtraText.Text = $"+{_hub.ExtraCount}";

        ApplySignalLayout();
    }

    // --------------------------------------------------
    // Hover
    // --------------------------------------------------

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

    // --------------------------------------------------
    // Lifecycle
    // --------------------------------------------------

    /// <summary>
    /// Window destroyed externally (e.g. Explorer restart).
    /// </summary>
    public void Retire()
    {
        Detach();

        DockContent.Content = null;
        _dockViews.Clear();
    }

    /// <summary>Отписка от всех внешних событий. Идемпотентна: вызывается из Closed и Retire.</summary>
    private void Detach()
    {
        if (_detached)
            return;

        _detached = true;

        _hub.Changed -= OnSignalsChanged;
        App.Instance.Settings.Changed -= ApplyAmbient;
        App.Instance.Settings.Changed -= Reposition;
        App.Instance.Ambient.Changed -= ApplyAmbient;
        DockRoot.SizeChanged -= OnDockSizeChanged;

        if (DockContent.Content is FrameworkElement current)
            current.Loaded -= OnDockContentLoaded;
    }
}
