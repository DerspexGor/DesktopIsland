using System.Diagnostics;

namespace DesktopIsland.Extensions.Docker;

/// <summary>Запуск docker CLI: таймаут, убийство дерева процессов, stderr в исключение.</summary>
internal static class DockerCli
{
    public static async Task RunAsync(string[] args, TimeSpan timeout, CancellationToken ct)
    {
        var info = new ProcessStartInfo("docker")
        {
            CreateNoWindow = true,
            UseShellExecute = false,
            RedirectStandardError = true
        };

        foreach (string arg in args)
            info.ArgumentList.Add(arg);

        using var process = Process.Start(info)
            ?? throw new InvalidOperationException("docker process failed to start");

        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        cts.CancelAfter(timeout);

        // stderr читаем параллельно: иначе переполненный буфер блокирует процесс
        var stderr = process.StandardError.ReadToEndAsync(CancellationToken.None);

        try { await process.WaitForExitAsync(cts.Token); }
        catch (OperationCanceledException) { try { process.Kill(true); } catch { } throw; }

        if (process.ExitCode != 0)
            throw new InvalidOperationException(await stderr);
    }
}