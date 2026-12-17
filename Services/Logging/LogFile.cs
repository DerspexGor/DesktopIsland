using DesktopIsland.Extensions;
using System.Diagnostics;
using System.Text;

namespace DesktopIsland.Services;

/// <summary>
/// Один файл лога: свой lock, ротация, throttle. Открывается лениво при первой записи.
/// Запись синхронная (AutoFlush): объёмы малы, зато при падении ничего не теряется.
/// </summary>
internal sealed class LogFile(string fileName, Func<string>? header = null) : ILogger
{
    private const int KeepFiles = 3;
    private const long MaxBytes = 1_000_000;
    private const int MaxThrottleKeys = 256;
    private static readonly TimeSpan ThrottleWindow = TimeSpan.FromMinutes(1);
    private static readonly TimeSpan RetryAfterFailure = TimeSpan.FromSeconds(30);

    private sealed class Throttle
    {
        public DateTime Last;
        public int Suppressed;
    }

    private readonly string _baseName = Path.GetFileNameWithoutExtension(fileName);
    private readonly string _extension = Path.GetExtension(fileName);
    private readonly Lock _gate = new();
    private readonly Dictionary<string, Throttle> _throttles = [];

    private StreamWriter? _writer;
    private long _size;
    private DateTime _retryAt = DateTime.MinValue;     // после сбоя диска до этого момента не пытаемся писать

    public void Info(string message) => Write("INFO", message, null, null);

    public void Warn(string message, Exception? ex = null, string? throttleKey = null) =>
        Write("WARN", message, ex, throttleKey);

    public void Error(string message, Exception? ex = null, string? throttleKey = null) =>
        Write("ERROR", message, ex, throttleKey);

    private void Write(string level, string message, Exception? ex, string? throttleKey)
    {
        try
        {
            lock (_gate)
            {
                int suppressed = 0;

                // Ключ учитывает уровень: Warn не должен заглушать Error с тем же ключом
                if (throttleKey is not null && IsThrottled($"{level}:{throttleKey}", out suppressed))
                    return;

                if (suppressed > 0)
                    message += $" (+{suppressed} suppressed)";

                // Только в отладчике (вызов убирается из Release)
                Debug.WriteLine($"[{level}] [{_baseName}] {message}{(ex is null ? "" : " | " + ex.Message)}");

                if (DateTime.UtcNow < _retryAt)
                    return;

                try
                {
                    WriteLine(level, message, ex);
                }
                catch (Exception io)
                {
                    // Диск, права, блокировка: логгер не роняет приложение и не долбит диск на каждую запись
                    CloseWriter();
                    _retryAt = DateTime.UtcNow + RetryAfterFailure;
                    Debug.WriteLine($"[LogFile] {_baseName}: write failed: {io.Message}");
                }
            }
        }
        catch
        {
            // Логгер не должен ронять приложение.
        }
    }

    private void WriteLine(string level, string message, Exception? ex)
    {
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

    /// <summary>true: запись подавлена. suppressed: сколько записей этого ключа было подавлено до текущей.</summary>
    private bool IsThrottled(string key, out int suppressed)
    {
        suppressed = 0;
        var now = DateTime.UtcNow;

        if (_throttles.TryGetValue(key, out var state))
        {
            if (now - state.Last < ThrottleWindow)
            {
                state.Suppressed++;
                return true;
            }

            suppressed = state.Suppressed;
            state.Suppressed = 0;
            state.Last = now;
            return false;
        }

        if (_throttles.Count >= MaxThrottleKeys)
            _throttles.Clear();

        _throttles[key] = new Throttle { Last = now };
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

        if (header is not null)
        {
            string line = $"{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff} INFO  {header()}";
            _writer.WriteLine(line);
            _size += Encoding.UTF8.GetByteCount(line) + 2;
        }
    }

    private void CloseWriter()
    {
        try { _writer?.Dispose(); }
        catch { }

        _writer = null;
        _size = 0;
    }

    private void Rotate()
    {
        CloseWriter();

        File.Delete(PathOf(KeepFiles - 1));

        for (int i = KeepFiles - 2; i >= 0; i--)
        {
            if (File.Exists(PathOf(i)))
                File.Move(PathOf(i), PathOf(i + 1), overwrite: true);
        }
    }
}
