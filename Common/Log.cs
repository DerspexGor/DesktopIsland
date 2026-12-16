
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace DesktopIsland.Common;

public static class Log
{
    private const string AppLogName = "desktopisland.log";
    public static string Version { get; private set; } = "?";
    private static readonly LogFile AppLog = new(AppLogName);
    private static readonly ConcurrentDictionary<string, LogFile> Files = new();

    public static string LogDirectory => AppPaths.LogDirectory;
    public static string AppLogPath => Path.Combine(AppPaths.LogDirectory, AppLogName);

    public static void Info(string message) => AppLog.Info(message);

    public static void Warn(string message, Exception? ex = null, string? throttleKey = null) =>
        AppLog.Warn(message, ex, throttleKey);

    public static void Error(string message, Exception? ex = null, string? throttleKey = null) =>
        AppLog.Error(message, ex, throttleKey);

    /// <summary>
    /// Логгер категории (ext-{id}.log). Вызывается только из ExtensionHost:
    /// расширения получают свой логгер через host.Log.
    /// Повторный вызов с тем же id возвращает тот же экземпляр.
    /// </summary>
    public static ILogger For(string id) =>
        Files.GetOrAdd(id, static id => new LogFile(
            $"ext-{id}.log",
            static () => $"===== session, DesktopIsland {Version} ====="));

    public static void SessionStart(string version, bool packaged)
    {
        Version = version;
        Info($"===== DesktopIsland {version} started =====");
        Info($"{(packaged ? "Packaged (MSIX)" : "Unpackaged")}; OS {Environment.OSVersion.Version}; " +
             $"{RuntimeInformation.FrameworkDescription}; {RuntimeInformation.ProcessArchitecture}");
    }
}
