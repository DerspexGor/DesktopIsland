
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace DesktopIsland.Common;

public static class Log
{
    private static readonly LogFile AppLog = new("desktopisland.log");
    private static readonly ConcurrentDictionary<string, LogFile> Files = new();

    public static string LogDirectory => AppPaths.LogDirectory;

    public static void Info(string message) => AppLog.Info(message);

    public static void Warn(string message, Exception? ex = null, string? throttleKey = null) =>
        AppLog.Warn(message, ex, throttleKey);

    public static void Error(string message, Exception? ex = null, string? throttleKey = null) =>
        AppLog.Error(message, ex, throttleKey);

    /// <summary>
    /// Логгер категории (ext-{id}.log).
    /// Повторный вызов с тем же id возвращает тот же экземпляр.
    /// </summary>
    public static ILogger For(string id) =>
        Files.GetOrAdd(id, static id => new LogFile($"ext-{id}.log"));

    public static void SessionStart(string version, bool packaged)
    {
        Info($"===== DesktopIsland {version} started =====");
        Info($"{(packaged ? "Packaged (MSIX)" : "Unpackaged")}; OS {Environment.OSVersion.Version}; " +
             $"{RuntimeInformation.FrameworkDescription}; {RuntimeInformation.ProcessArchitecture}");
    }
}
