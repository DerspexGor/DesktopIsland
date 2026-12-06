
using System.Diagnostics;

namespace DesktopIsland.Extensions.Docker;

/// <summary>
/// Запуск docker CLI: таймаут, убийство дерева процессов, stderr в исключение.
/// </summary>
internal static class DockerCli
{
    private static readonly TimeSpan Timeout = TimeSpan.FromMinutes(3);

    // Docker Desktop
    public static Task StartEngineAsync(CancellationToken ct) =>
        RunAsync(["desktop", "start"], Timeout, ct);

    public static Task StopEngineAsync(CancellationToken ct) =>
        RunAsync(["desktop", "stop"], Timeout, ct);

    // Compose-проекты
    public static Task StartProjectAsync(string project, CancellationToken ct) =>
        RunAsync(["compose", "-p", project, "start", "--wait"], Timeout, ct);

    public static Task StopProjectAsync(string project, CancellationToken ct) =>
        RunAsync(["compose", "-p", project, "stop"], Timeout, ct);

    private static async Task RunAsync(
        string[] args,
        TimeSpan timeout,
        CancellationToken ct)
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

        var stderr = process.StandardError.ReadToEndAsync(CancellationToken.None);

        try
        {
            await process.WaitForExitAsync(cts.Token);
        }
        catch (OperationCanceledException)
        {
            try { process.Kill(true); } catch { }
            throw;
        }

        if (process.ExitCode != 0)
            throw new InvalidOperationException(await stderr);
    }
}
