using System.Diagnostics;

namespace DesktopIsland.Extensions.Docker;

/// <summary>
/// Соединение с Engine через `docker system dial-stdio`: читает stdout процесса, пишет в его stdin.
/// Схемы ssh://, tcp://, TLS обрабатывает сам CLI. Если процесс завершился с ошибкой,
/// вместо обрыва потока бросается IOException с текстом из stderr. Dispose завершает процесс.
/// </summary>
internal sealed class DialStdioStream : Stream
{
    private static readonly TimeSpan ExitWait = TimeSpan.FromSeconds(2);

    private readonly Process _process;
    private readonly Stream _stdout;
    private readonly Stream _stdin;
    private readonly Task<string> _stderr;

    public DialStdioStream(Process process)
    {
        _process = process;
        _stdout = process.StandardOutput.BaseStream;
        _stdin = process.StandardInput.BaseStream;
        _stderr = process.StandardError.ReadToEndAsync();
    }

    public override bool CanRead => true;
    public override bool CanWrite => true;
    public override bool CanSeek => false;

    public override long Length => throw new NotSupportedException();

    public override long Position
    {
        get => throw new NotSupportedException();
        set => throw new NotSupportedException();
    }

    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

    public override void SetLength(long value) => throw new NotSupportedException();

    // ───────────── Чтение ─────────────

    public override int Read(byte[] buffer, int offset, int count) =>
        Read(buffer.AsSpan(offset, count));

    public override int Read(Span<byte> buffer)
    {
        int read = _stdout.Read(buffer);

        if (read == 0 && FailureAsync().GetAwaiter().GetResult() is { } failure)
            throw failure;

        return read;
    }

    public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken ct) =>
        ReadAsync(buffer.AsMemory(offset, count), ct).AsTask();

    public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken ct = default)
    {
        int read = await _stdout.ReadAsync(buffer, ct);

        // Конец потока: либо Engine закрыл соединение штатно, либо docker упал. Во втором случае нужен текст ошибки
        if (read == 0 && await FailureAsync() is { } failure)
            throw failure;

        return read;
    }

    // ───────────── Запись ─────────────

    public override void Write(byte[] buffer, int offset, int count) =>
        Write(buffer.AsSpan(offset, count));

    public override void Write(ReadOnlySpan<byte> buffer)
    {
        try
        {
            _stdin.Write(buffer);
        }
        catch (IOException)
        {
            // Канал закрыт: docker уже завершился
            if (FailureAsync().GetAwaiter().GetResult() is { } failure)
                throw failure;

            throw;
        }
    }

    public override Task WriteAsync(byte[] buffer, int offset, int count, CancellationToken ct) =>
        WriteAsync(buffer.AsMemory(offset, count), ct).AsTask();

    public override async ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken ct = default)
    {
        try
        {
            await _stdin.WriteAsync(buffer, ct);
        }
        catch (IOException)
        {
            if (await FailureAsync() is { } failure)
                throw failure;

            throw;
        }
    }

    public override void Flush() => _stdin.Flush();

    public override Task FlushAsync(CancellationToken ct) => _stdin.FlushAsync(ct);

    // ───────────── Ошибка процесса ─────────────

    /// <summary>Если docker завершился с ненулевым кодом: IOException с первой строкой stderr. Иначе null.</summary>
    private async Task<IOException?> FailureAsync()
    {
        try
        {
            using var cts = new CancellationTokenSource(ExitWait);
            await _process.WaitForExitAsync(cts.Token);

            if (_process.ExitCode == 0)
                return null;

            string error = "";

            try { error = (await _stderr.WaitAsync(ExitWait)).Trim(); }
            catch { }

            int end = error.IndexOfAny(['\r', '\n']);
            string message = end < 0 ? error : error[..end];

            return new IOException(message.Length > 0
                ? message
                : $"docker exited with code {_process.ExitCode}");
        }
        catch
        {
            // процесс ещё работает или уже освобождён: ошибки нет
            return null;
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            try
            {
                if (!_process.HasExited)
                    _process.Kill(true);
            }
            catch { }

            _process.Dispose();
        }

        base.Dispose(disposing);
    }
}
