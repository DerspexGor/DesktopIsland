using DesktopIsland.Services;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using System.Diagnostics;

namespace DesktopIsland.UI;

public sealed partial class AboutPage : UserControl
{
    public string Version { get; } = $"Version {AppInfo.Version.ToString(3)}";
    public string LogPath { get; } = AppLog.LogDirectory;

    public AboutPage() => InitializeComponent();

    private void OnOpenLog(object sender, RoutedEventArgs e) =>
        Launch("notepad.exe", $"\"{AppLog.AppLogPath}\"", requireFile: true);

    private void OnShowInFolder(object sender, RoutedEventArgs e)
    {
        string args = File.Exists(AppLog.AppLogPath)
            ? $"/select,\"{AppLog.AppLogPath}\""
            : $"\"{AppLog.LogDirectory}\"";

        Launch("explorer.exe", args);
    }

    private void Launch(string exe, string args, bool requireFile = false)
    {
        LogsError.IsOpen = false;

        try
        {
            if (requireFile && !File.Exists(AppLog.AppLogPath))
                throw new FileNotFoundException("Log file doesn't exist yet", AppLog.AppLogPath);

            Process.Start(new ProcessStartInfo(exe, args) { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            AppLog.Warn($"Couldn't launch {exe} for the log", ex, throttleKey: "open-log");
            LogsError.IsOpen = true;
        }
    }
}
