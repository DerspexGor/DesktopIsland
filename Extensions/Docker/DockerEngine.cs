using System.Diagnostics;

namespace DesktopIsland.Extensions.Docker;

/// <summary>Запуск и остановка самого Docker Desktop через его CLI.</summary>
public static class DockerEngine
{
    private static readonly TimeSpan Timeout = TimeSpan.FromMinutes(3);

    public static Task StartAsync(CancellationToken ct) => DockerCli.RunAsync(["desktop", "start"], Timeout, ct); // ждёт готовности
    public static Task StopAsync(CancellationToken ct) => DockerCli.RunAsync(["desktop", "stop"], Timeout, ct);
}