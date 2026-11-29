using System.Diagnostics;

namespace DesktopIsland.Extensions.Docker;

/// <summary>Запуск и остановка самого Docker Desktop через его CLI.</summary>
public static class DockerEngine
{
    private static readonly TimeSpan Timeout = TimeSpan.FromMinutes(3);

    public static Task StartAsync(CancellationToken ct) => RunAsync("desktop start", ct); // ждёт готовности
    public static Task StopAsync(CancellationToken ct) => RunAsync("desktop stop", ct);

    private static async Task RunAsync(string args, CancellationToken ct)
    {
        using var process = Process.Start(new ProcessStartInfo("docker", args)
        {
            CreateNoWindow = true,
            UseShellExecute = false,
            RedirectStandardError = true
        }) ?? throw new InvalidOperationException("docker process failed to start");

        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        cts.CancelAfter(Timeout);

        try { await process.WaitForExitAsync(cts.Token); }
        catch (OperationCanceledException) { try { process.Kill(true); } catch { } throw; }

        if (process.ExitCode != 0)
            throw new InvalidOperationException(await process.StandardError.ReadToEndAsync(ct));
    }
}