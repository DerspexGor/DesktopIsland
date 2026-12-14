using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;

namespace DesktopIsland.Common;

/// <summary>
/// Файловый лог: LocalAppData\DesktopIsland\logs\desktopisland.log (в MSIX путь виртуализуется, см. LogDirectory).
/// Любой поток. Запись сразу на диск (AutoFlush): последние строки переживают краш. Сам никогда не бросает.
/// </summary>
public static class Log
{
    private const int KeepFiles = 3;                  // desktopisland.log, .1.log, .2.log
    private const long MaxBytes = 1_000_000;
    private static readonly TimeSpan ThrottleWindow = TimeSpan.FromMinutes(1);

    private static readonly Lock Gate = new();
    private static readonly Dictionary<string, DateTime> LastByKey = [];

    private static StreamWriter? _writer;
    private static long _size;

    public static string LogDirectory { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DesktopIsland", "logs");

    public static void Info(string message) => Write("INFO", message, null, null);

    /// <param name="throttleKey">Повторяющееся сообщение: с тем же ключом не чаще раза в минуту.</param>
    public static void Warn(string message, Exception? ex = null, string? throttleKey = null) =>
        Write("WARN", message, ex, throttleKey);

    public static void Error(string message, Exception? ex = null, string? throttleKey = null) =>
        Write("ERROR", message, ex, throttleKey);

    public static void SessionStart(string version, bool packaged)
    {
        Info($"===== DesktopIsland {version} started =====");
        Info($"{(packaged ? "Packaged (MSIX)" : "Unpackaged")}; OS {Environment.OSVersion.Version}; " +
             $"{RuntimeInformation.FrameworkDescription}; {RuntimeInformation.ProcessArchitecture}");
    }

    private static void Write(string level, string message, Exception? ex, string? throttleKey)
    {
#if DEBUG
        Debug.WriteLine($"[{level}] {message}{(ex is null ? "" : " | " + ex.Message)}");
#endif
        try
        {
            lock (Gate)
            {
                if (throttleKey is not null && IsThrottled(throttleKey))
                    return;

                EnsureWriter();

                var line = new StringBuilder()
                    .Append(DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff"))
                    .Append(' ').Append(level.PadRight(5))
                    .Append(" [T").Append(Environment.CurrentManagedThreadId).Append("] ")
                    .Append(message);

                if (ex is not null)
                    line.AppendLine().Append(ex);          // тип, сообщение, стек, InnerException

                string text = line.ToString();
                _writer!.WriteLine(text);
                _size += Encoding.UTF8.GetByteCount(text) + 2;

                if (_size >= MaxBytes)
                    Rotate();
            }
        }
        catch
        {
            // логгер не должен ронять приложение
        }
    }

    private static bool IsThrottled(string key)
    {
        var now = DateTime.UtcNow;

        if (LastByKey.TryGetValue(key, out var last) && now - last < ThrottleWindow)
            return true;

        LastByKey[key] = now;
        return false;
    }

    private static string PathOf(int index) => Path.Combine(
        LogDirectory, index == 0 ? "desktopisland.log" : $"desktopisland.{index}.log");

    private static void EnsureWriter()
    {
        if (_writer is not null)
            return;

        Directory.CreateDirectory(LogDirectory);

        // FileShare.ReadWrite: файл можно открыть в Блокноте, пока приложение работает
        var stream = new FileStream(PathOf(0), FileMode.Append, FileAccess.Write, FileShare.ReadWrite);
        _size = stream.Length;
        _writer = new StreamWriter(stream, new UTF8Encoding(false)) { AutoFlush = true };
    }

    private static void Rotate()
    {
        _writer?.Dispose();
        _writer = null;
        _size = 0;

        File.Delete(PathOf(KeepFiles - 1));

        for (int i = KeepFiles - 2; i >= 0; i--)
        {
            if (File.Exists(PathOf(i)))
                File.Move(PathOf(i), PathOf(i + 1), overwrite: true);
        }
    }
}
