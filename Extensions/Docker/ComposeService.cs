namespace DesktopIsland.Extensions.Docker;

/// <summary>Управление compose-проектом целиком через Compose CLI. Проект находится по labels, файлы не нужны.</summary>
internal static class ComposeService
{
    private static readonly TimeSpan Timeout = TimeSpan.FromMinutes(3);

    /// <summary>Поднимает остановленные сервисы в порядке depends_on и ждёт healthcheck.</summary>
    public static Task StartAsync(string project, CancellationToken ct)
    {
        return DockerCli.RunAsync(["compose", "-p", project, "start", "--wait"], Timeout, ct);
    }

    public static Task StopAsync(string project, CancellationToken ct)
    {
        return DockerCli.RunAsync(["compose", "-p", project, "stop"], Timeout, ct);
    }
}