using System.Diagnostics;
using System.Text;

namespace DesktopIsland.Common;

public interface ILogger
{
    void Info(string message);
    void Warn(string message, Exception? ex = null, string? throttleKey = null);
    void Error(string message, Exception? ex = null, string? throttleKey = null);
}

/// <summary>Один файл лога: свой lock, ротация, throttle. Открывается лениво при первой записи.</summary>
internal sealed class LogFile(string fileName, Func<string>? header = null) : ILogger
{
    private readonly Func<string>? _header = header;
    private const int KeepFiles = 3;
    private const long MaxBytes = 1_000_000;
    private static readonly TimeSpan ThrottleWindow = TimeSpan.FromMinutes(1);

    private readonly string _baseName = Path.GetFileNameWithoutExtension(fileName);
    private readonly string _extension = Path.GetExtension(fileName);
    private readonly Lock _gate = new();
    private readonly Dictionary<string, DateTime> _lastByKey = [];

    private StreamWriter? _writer;
    private long _size;

    public void Info(string message) => Write("INFO", message, null, null);

    public void Warn(string message, Exception? ex = null, string? throttleKey = null) =>
        Write("WARN", message, ex, throttleKey);

    public void Error(string message, Exception? ex = null, string? throttleKey = null) =>
        Write("ERROR", message, ex, throttleKey);

    private void Write(string level, string message, Exception? ex, string? throttleKey)
    {
#if DEBUG
        Debug.WriteLine($"[{level}] [{_baseName}] {message}{(ex is null ? "" : " | " + ex.Message)}");
#endif
        try
        {
            lock (_gate)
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
                    line.AppendLine().Append(ex);

                string text = line.ToString();
                _writer!.WriteLine(text);
                _size += Encoding.UTF8.GetByteCount(text) + 2;

                if (_size >= MaxBytes)
                    Rotate();
            }
        }
        catch
        {
            // Логгер не должен ронять приложение.
        }
    }

    private bool IsThrottled(string key)
    {
        var now = DateTime.UtcNow;

        if (_lastByKey.TryGetValue(key, out var last) && now - last < ThrottleWindow)
            return true;

        _lastByKey[key] = now;
        return false;
    }

    private string PathOf(int index) => Path.Combine(
        AppPaths.LogDirectory,
        index == 0
            ? $"{_baseName}{_extension}"
            : $"{_baseName}.{index}{_extension}");

    private void EnsureWriter()
    {
        if (_writer is not null)
            return;

        Directory.CreateDirectory(AppPaths.LogDirectory);

        var stream = new FileStream(
            PathOf(0),
            FileMode.Append,
            FileAccess.Write,
            FileShare.ReadWrite);

        _size = stream.Length;

        _writer = new StreamWriter(stream, new UTF8Encoding(false))
        {
            AutoFlush = true
        };

        if (_header is not null)
        {
            string line = $"{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff} INFO  {_header()}";
            _writer.WriteLine(line);
            _size += Encoding.UTF8.GetByteCount(line) + 2;
        }
    }

    private void Rotate()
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
