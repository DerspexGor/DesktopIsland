using System.Text.Json;

namespace DesktopIsland.Extensions.Docker;

/// <summary>Docker context и адрес его Engine (Endpoints.docker.Host в `docker context inspect`).</summary>
internal sealed record DockerEndpoint(string ContextName, string Host)
{
    private const string PipePrefix = "npipe://";

    /// <summary>"ssh", "tcp", "npipe"…: для сообщений об ошибках.</summary>
    public string Scheme => Host.IndexOf("://", StringComparison.Ordinal) is > 0 and var i
        ? Host[..i]
        : "unknown";

    /// <summary>Подключаемся напрямую (пока только именованный канал).</summary>
    public bool IsSupported => TryGetPipe(out _, out _);

    /// <summary>Endpoint принадлежит Docker Desktop: локальный канал dockerDesktop*Engine.</summary>
    public bool IsDockerDesktop =>
        TryGetPipe(out string server, out string name)
        && server == "."
        && name.StartsWith("dockerDesktop", StringComparison.OrdinalIgnoreCase);

    /// <summary>"npipe:////./pipe/name" → server ".", name "name".</summary>
    public bool TryGetPipe(out string server, out string name)
    {
        server = "";
        name = "";

        if (!Host.StartsWith(PipePrefix, StringComparison.OrdinalIgnoreCase))
            return false;

        string path = Host[PipePrefix.Length..].Replace('/', '\\');      // \\.\pipe\name
        int i = path.IndexOf(@"\pipe\", StringComparison.OrdinalIgnoreCase);

        if (i < 0)
            return false;

        name = path[(i + @"\pipe\".Length)..];
        server = path[..i].Trim('\\');

        if (server.Length == 0)
            server = ".";

        return name.Length > 0;
    }

    /// <summary>Разбирает вывод `docker context inspect`: JSON-массив, берём первый элемент.</summary>
    public static DockerEndpoint FromInspect(string json)
    {
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;

        if (root.ValueKind != JsonValueKind.Array || root.GetArrayLength() == 0)
            throw new FormatException("docker context inspect returned no context");

        var context = root[0];

        string name = context.GetProperty("Name").GetString() ?? "";
        string host = context.GetProperty("Endpoints").GetProperty("docker").GetProperty("Host").GetString() ?? "";

        return new DockerEndpoint(name, host);
    }
}
