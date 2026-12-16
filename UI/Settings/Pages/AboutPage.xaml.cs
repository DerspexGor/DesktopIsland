using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using System.Diagnostics;
using Windows.ApplicationModel;
using Windows.System;

namespace DesktopIsland.UI;

public sealed partial class AboutPage : UserControl
{
    public string Version { get; } = GetVersion();
    public string LogPath { get; } = Log.LogDirectory;

    public AboutPage() => InitializeComponent();

    // MSIX: версия из манифеста. Unpackaged: из сборки.
    private static string GetVersion()
    {
        string version;

        try
        {
            var v = Package.Current.Id.Version;
            version = $"{v.Major}.{v.Minor}.{v.Build}";
        }
        catch
        {
            version = typeof(App).Assembly.GetName().Version?.ToString(3) ?? "?";
        }

        return $"Version {version}";
    }

    private void OnOpenLog(object sender, RoutedEventArgs e) =>
        Launch("notepad.exe", $"\"{Log.AppLogPath}\"", requireFile: true);

    private void OnShowInFolder(object sender, RoutedEventArgs e)
    {
        string args = File.Exists(Log.AppLogPath)
            ? $"/select,\"{Log.AppLogPath}\""
            : $"\"{Log.LogDirectory}\"";

        Launch("explorer.exe", args);
    }

    private void Launch(string exe, string args, bool requireFile = false)
    {
        LogsError.IsOpen = false;

        try
        {
            if (requireFile && !File.Exists(Log.AppLogPath))
                throw new FileNotFoundException("Log file doesn't exist yet", Log.AppLogPath);

            Process.Start(new ProcessStartInfo(exe, args) { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            Log.Warn($"Couldn't launch {exe} for the log", ex, throttleKey: "open-log");
            LogsError.IsOpen = true;
        }
    }
}
