using DesktopIsland.Services;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Windows.ApplicationModel;
using Windows.System;

namespace DesktopIsland.UI;

public sealed partial class GeneralPage : UserControl
{
    private bool _updating;   // программная смена IsOn не должна вызывать Toggled

    public GeneralPage() => InitializeComponent();

    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        App.Instance.Settings.SaveFailed += OnSaveFailed;
        LoadAutoHide();
        await SafeRefreshAsync();
    }

    private void OnUnloaded(object sender, RoutedEventArgs e) =>
        App.Instance.Settings.SaveFailed -= OnSaveFailed;

    private void OnSaveFailed(Exception ex) => SaveError.IsOpen = true;

    private void OnAutoHideToggled(object sender, RoutedEventArgs e)
    {
        if (_updating)
            return;

        bool on = AutoHideSwitch.IsOn;
        App.Instance.Settings.Update(a => a.Dock.AutoHide = on);
    }

    private async void OnStartupToggled(object sender, RoutedEventArgs e)
    {
        if (_updating)
            return;

        try
        {
            await StartupService.SetAsync(StartupSwitch.IsOn);
        }
        catch (Exception ex)
        {
            AppLog.Error("Startup toggle failed", ex);
        }

        await SafeRefreshAsync();
    }

    private async Task SafeRefreshAsync()
    {
        try
        {
            await RefreshAsync();
        }
        catch (Exception ex)
        {
            AppLog.Error("Startup state refresh failed", ex, throttleKey: "startup-refresh");
            Apply(isOn: false, enabled: false, "Couldn't read the startup state");
        }
    }

    private async void OnOpenStartupSettings(object sender, RoutedEventArgs e)
    {
        try
        {
            await Launcher.LaunchUriAsync(new Uri("ms-settings:startupapps"));
        }
        catch (Exception ex)
        {
            AppLog.Warn("Couldn't open Windows startup settings", ex, throttleKey: "open-startup-settings");
        }
    }

    private void LoadAutoHide()
    {
        _updating = true;
        AutoHideSwitch.IsOn = App.Instance.Settings.Current.Dock.AutoHide;
        _updating = false;
    }

    private async Task RefreshAsync()
    {
        var startup = App.Instance.Startup;

        if (!StartupService.IsSupported)
        {
            Apply(isOn: false, enabled: false, "Available only in the installed (MSIX) version");
            return;
        }

        switch (await StartupService.GetStateAsync())
        {
            case StartupTaskState.Enabled:
                Apply(true, true);
                break;
            case StartupTaskState.EnabledByPolicy:
                Apply(true, false, "Enabled by your organization");
                break;
            case StartupTaskState.DisabledByPolicy:
                Apply(false, false, "Disabled by your organization");
                break;
            case StartupTaskState.DisabledByUser:
                Apply(false, false, "Turned off in Windows. Re-enable it there.", showLink: true);
                break;
            default:
                Apply(false, true);
                break;
        }
    }

    private void Apply(bool isOn, bool enabled, string? hint = null, bool showLink = false)
    {
        _updating = true;
        StartupSwitch.IsOn = isOn;
        StartupSwitch.IsEnabled = enabled;
        _updating = false;

        StartupHint.Text = hint ?? "";
        StartupHint.Visibility = hint is null ? Visibility.Collapsed : Visibility.Visible;
        StartupLink.Visibility = showLink ? Visibility.Visible : Visibility.Collapsed;
    }

}
