using DesktopIsland.Services;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media.Imaging;

namespace DesktopIsland.UI;

/// <summary>Строка списка логов: приложение или расширение. Exists проверяется при создании страницы.</summary>
public sealed record LogEntry(string Title, string FilePath, bool Exists)
{
    public string FileName => Path.GetFileName(FilePath);

    public static LogEntry Create(string title, string filePath) =>
        new(title, filePath, File.Exists(filePath));
}

public sealed partial class AboutPage : UserControl
{
    public string Version { get; } = $"Version {AppInfo.Version.ToString(3)}";
    public string LogPath { get; } = AppLog.LogDirectory;

    /// <summary>Лог приложения и по одному логу на каждое созданное расширение (включая выключенные и упавшие).</summary>
    public IReadOnlyList<LogEntry> Logs { get; } = BuildLogs();

    public AboutPage()
    {
        InitializeComponent();

        AppLogo.Source = new BitmapImage(new Uri(
            Path.Combine(AppContext.BaseDirectory, "Assets", "Square44x44Logo.scale-200.png")));
    }

    private static List<LogEntry> BuildLogs()
    {
        var logs = new List<LogEntry> { LogEntry.Create("Application", AppLog.AppLogPath) };

        foreach (var extension in App.Instance.Extensions)
            logs.Add(LogEntry.Create(extension.Name, AppLog.PathFor(extension.Id)));

        return logs;
    }

    private void OnOpenLog(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { DataContext: LogEntry entry })
            LogsError.IsOpen = !LogLauncher.Open(entry.FilePath);
    }

    private void OnShowInFolder(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { DataContext: LogEntry entry })
            LogsError.IsOpen = !LogLauncher.ShowInFolder(entry.FilePath);
    }
}
