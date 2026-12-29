using DesktopIsland.Services;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;

namespace DesktopIsland.UI;

public sealed partial class AppearancePage : UserControl
{
    private const double MaxGap = 100;
    private const double MaxOffset = 400;

    // Пресеты ручного режима, DIP. Ширина кнопки с текстом зависит от погоды и языка: это приближение
    private const double IconOnlyLeft = 62;
    private const double IconOnlyRight = 64;
    private const double IconAndText = 170;

    private readonly DispatcherQueueTimer _apply;
    private bool _loading = true;       // программная установка значений не сохраняется
    private DockSide _side;

    public AppearancePage()
    {
        InitializeComponent();

        // Ползунок шлёт много событий: сохраняем не на каждое
        _apply = DispatcherQueue.GetForCurrentThread().CreateTimer();
        _apply.Interval = TimeSpan.FromMilliseconds(100);
        _apply.IsRepeating = false;
        _apply.Tick += (_, _) => SaveOffset();
    }

    private static DockSettings Dock => App.Instance.Settings.Current.Dock;

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        _loading = true;
        ThemeBox.SelectedIndex = (int)App.Instance.Settings.Current.Theme;
        ModeButtons.SelectedIndex = Dock.ManualPosition ? 1 : 0;
        LoadOffset();
        _loading = false;
    }

    private void OnUnloaded(object sender, RoutedEventArgs e)
    {
        if (_apply.IsRunning)
        {
            _apply.Stop();
            SaveOffset();
        }
    }

    private void LoadOffset()
    {
        _side = WindowHelper.GetDockSide();
        bool manual = Dock.ManualPosition;

        OffsetSlider.Maximum = manual ? MaxOffset : MaxGap;
        OffsetSlider.Value = !manual ? Dock.AutoGap
            : _side == DockSide.Left ? Dock.ManualOffsetLeft
            : Dock.ManualOffsetRight;

        Presets.Visibility = manual ? Visibility.Visible : Visibility.Collapsed;
        WidgetsWarning.IsOpen = !manual && WindowHelper.AreWidgetsUndetected();
        UpdateLabel();
    }

    private void UpdateLabel()
    {
        string what = !Dock.ManualPosition ? "Gap to the neighbor"
            : _side == DockSide.Left ? "Distance from the left edge"
            : "Distance from the tray";

        OffsetLabel.Text = $"{what}: {OffsetSlider.Value:0}";
    }

    private void OnThemeChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_loading || ThemeBox.SelectedIndex < 0)
            return;

        var theme = (AppTheme)ThemeBox.SelectedIndex;
        App.Instance.Settings.Update(a => a.Theme = theme);
    }

    private void OnModeChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_loading || ModeButtons.SelectedIndex < 0)
            return;

        _apply.Stop();

        bool manual = ModeButtons.SelectedIndex == 1;
        App.Instance.Settings.Update(a => a.Dock.ManualPosition = manual);

        _loading = true;
        LoadOffset();
        _loading = false;
    }

    private void OnOffsetChanged(object sender, RangeBaseValueChangedEventArgs e)
    {
        if (_loading)
            return;

        UpdateLabel();

        if (!_apply.IsRunning)
            _apply.Start();
    }

    private void SaveOffset()
    {
        double value = OffsetSlider.Value;

        App.Instance.Settings.Update(a =>
        {
            if (!a.Dock.ManualPosition)
                a.Dock.AutoGap = value;
            else if (_side == DockSide.Left)
                a.Dock.ManualOffsetLeft = value;
            else
                a.Dock.ManualOffsetRight = value;
        });
    }

    private void OnIconPreset(object sender, RoutedEventArgs e) =>
        OffsetSlider.Value = _side == DockSide.Left ? IconOnlyLeft : IconOnlyRight;

    private void OnTextPreset(object sender, RoutedEventArgs e) => OffsetSlider.Value = IconAndText;
}
