using DesktopIsland.Extensions;
using System.Collections.Concurrent;
using System.Runtime.InteropServices;

namespace DesktopIsland.Services;

/// <summary>
/// Общий лог приложения (desktopisland.log) и фабрика логгеров расширений (ext-{id}.log).
/// Расширения сюда не пишут: свой ILogger они получают от хоста (IExtensionHost.Log).
/// Класс не в Common намеренно: Common подключён глобально, а AppLog нужен только коду приложения,
/// так что обращение к нему из расширения не компилируется без явного using.
/// </summary>
public static class AppLog
{
    private const string AppLogName = "desktopisland.log";

    private static readonly LogFile Main = new(AppLogName);
    private static readonly ConcurrentDictionary<string, LogFile> ExtensionFiles = new();

    public static string LogDirectory => AppPaths.LogDirectory;
    public static string AppLogPath => Path.Combine(AppPaths.LogDirectory, AppLogName);

    /// <summary>Путь к логу расширения. Файл появляется при первой записи, поэтому может не существовать.</summary>
    public static string PathFor(string id) => Path.Combine(AppPaths.LogDirectory, ExtensionFileName(id));

    private static string ExtensionFileName(string id) => $"ext-{id}.log";

    public static void Info(string message) => Main.Info(message);

    public static void Warn(string message, Exception? ex = null, string? throttleKey = null) =>
        Main.Warn(message, ex, throttleKey);

    public static void Error(string message, Exception? ex = null, string? throttleKey = null) =>
        Main.Error(message, ex, throttleKey);

    /// <summary>
    /// Логгер расширения. Вызывается только из ExtensionHost.
    /// Повторный вызов с тем же id возвращает тот же экземпляр.
    /// </summary>
    public static ILogger For(string id) =>
        ExtensionFiles.GetOrAdd(id, static id => new LogFile(
            ExtensionFileName(id),
            static () => $"===== session, DesktopIsland {AppInfo.Version} ====="));

    public static void SessionStart()
    {
        Info($"===== DesktopIsland {AppInfo.Version} started =====");
        Info($"{(AppInfo.IsPackaged ? "Packaged (MSIX)" : "Unpackaged")}; OS {Environment.OSVersion.Version}; " +
             $"{RuntimeInformation.FrameworkDescription}; {RuntimeInformation.ProcessArchitecture}");
    }
}
