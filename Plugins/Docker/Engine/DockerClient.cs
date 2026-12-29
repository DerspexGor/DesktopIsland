using System.IO.Pipes;
using System.Net;
using System.Text.Json;

namespace DesktopIsland.Extensions.Docker;

public sealed record ContainerInfo(
    string Id, string Name, string State, string Status,
    string? Project, string? Service = null, string? Number = null)
{
    public string DisplayName =>
        Service is null ? Name : Number is null ? Service : $"{Service}-{Number}";
}

public sealed record ContainerStats(double CpuPercent, long MemoryBytes);

/// <summary>
/// Минимальный клиент Docker Engine API поверх именованного канала из endpoint активного context.
/// Dispose отменяет незавершённые запросы (они заканчиваются OperationCanceledException).
/// </summary>
public sealed partial class DockerClient : IDisposable
{
    private const string ProjectLabel = "com.docker.compose.project";
    private const string ServiceLabel = "com.docker.compose.service";
    private const string NumberLabel = "com.docker.compose.container-number";

    private readonly HttpClient _http;
    private readonly CancellationTokenSource _lifetime = new();
    private readonly string? _localPipePath;

    internal DockerClient(DockerEndpoint endpoint)
    {
        // Локальный pipe: прямое подключение. Всё остальное (ssh://, tcp://, TLS): через CLI
        bool direct = endpoint.TryGetPipe(out string server, out string pipeName);

#if DEBUG
        // Проверка механики dial-stdio на локальном Engine
        if (Environment.GetEnvironmentVariable("DESKTOPISLAND_FORCE_DIAL_STDIO") == "1")
            direct = false;
#endif

        // Статистика идёт параллельно по каждому контейнеру: без лимита это N одновременных соединений
        var handler = new SocketsHttpHandler { MaxConnectionsPerServer = 8 };

        if (direct)
        {
            _localPipePath = server == "." ? @"\\.\pipe\" + pipeName : null;

            handler.ConnectCallback = async (_, ct) =>
            {
                var pipe = new NamedPipeClientStream(
                    server, pipeName, PipeDirection.InOut, PipeOptions.Asynchronous);

                try
                {
                    await pipe.ConnectAsync(1000, ct);
                    return pipe;
                }
                catch
                {
                    await pipe.DisposeAsync();
                    throw;
                }
            };
        }
        else
        {
            string context = endpoint.ContextName;

            // Каждое соединение это отдельный процесс docker: ограничиваем параллелизм статистики
            handler.MaxConnectionsPerServer = 4;

            handler.ConnectCallback = (_, _) =>
                ValueTask.FromResult<Stream>(new DialStdioStream(DockerCli.StartDialStdio(context)));
        }

        _http = new HttpClient(handler)
        {
            BaseAddress = new Uri("http://localhost"), // хост не используется, запрос идёт в канал / процесс
            Timeout = TimeSpan.FromSeconds(30)         // stop контейнера может занять до ~10 с
        };
    }

    /// <summary>
    /// Дёшево: для локального канала проверяет, что он вообще существует.
    /// Нет канала: Engine не запущен, запрос слать не нужно.
    /// </summary>
    public bool CanConnect => _localPipePath is null || File.Exists(_localPipePath);

    public async Task<List<ContainerInfo>> GetContainersAsync(CancellationToken ct)
    {
        using var doc = await GetJsonAsync("/containers/json?all=true", ct);
        return [.. doc.RootElement.EnumerateArray().Select(ParseContainer)];
    }

    private static ContainerInfo ParseContainer(JsonElement c)
    {
        string id = c.GetProperty("Id").GetString()!;

        var names = c.GetProperty("Names");
        string name = names.GetArrayLength() > 0
            ? names[0].GetString()!.TrimStart('/')
            : id[..12];

        string? project = null, service = null, number = null;

        if (c.TryGetProperty("Labels", out var labels) && labels.ValueKind == JsonValueKind.Object)
        {
            project = Label(labels, ProjectLabel);
            service = Label(labels, ServiceLabel);
            number = Label(labels, NumberLabel);
        }

        return new ContainerInfo(
            id, name,
            c.GetProperty("State").GetString() ?? "",
            c.GetProperty("Status").GetString() ?? "",
            project, service, number);
    }

    private async Task<JsonDocument> GetJsonAsync(string path, CancellationToken ct)
    {
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(ct, _lifetime.Token);

        using var response = await _http.GetAsync(path, linked.Token);
        await EnsureSuccessAsync(response, linked.Token);

        await using var stream = await response.Content.ReadAsStreamAsync(linked.Token);
        return await JsonDocument.ParseAsync(stream, cancellationToken: linked.Token);
    }

    private static string? Label(JsonElement labels, string key) =>
        labels.TryGetProperty(key, out var v) && v.GetString() is { Length: > 0 } s ? s : null;

    /// <summary>Один ответ занимает ~1–2 с: Docker ждёт два цикла измерения, чтобы посчитать CPU.</summary>
    public async Task<ContainerStats> GetStatsAsync(string id, CancellationToken ct)
    {
        using var doc = await GetJsonAsync($"/containers/{id}/stats?stream=false", ct);
        var root = doc.RootElement;

        // CPU % = (cpu_delta / system_delta) * число_CPU * 100
        double cpuDelta = (Num(root, "cpu_stats", "cpu_usage", "total_usage") ?? 0)
                        - (Num(root, "precpu_stats", "cpu_usage", "total_usage") ?? 0);
        double systemDelta = (Num(root, "cpu_stats", "system_cpu_usage") ?? 0)
                           - (Num(root, "precpu_stats", "system_cpu_usage") ?? 0);
        double cpus = Num(root, "cpu_stats", "online_cpus") ?? 1;

        double cpu = cpuDelta > 0 && systemDelta > 0
            ? cpuDelta / systemDelta * cpus * 100
            : 0;

        // Память = usage - кэш (inactive_file для cgroups v2, cache для v1)
        double usage = Num(root, "memory_stats", "usage") ?? 0;
        double cache = Num(root, "memory_stats", "stats", "inactive_file")
                    ?? Num(root, "memory_stats", "stats", "cache")
                    ?? 0;

        return new ContainerStats(cpu, (long)Math.Max(usage - cache, 0));
    }

    /// <summary>
    /// Ошибка Engine с текстом демона ({"message": "..."}) вместо безликого EnsureSuccessStatusCode.
    /// StatusCode сохраняется: по нему Controller отличает, например, 503 Docker Desktop.
    /// </summary>
    private static async Task EnsureSuccessAsync(HttpResponseMessage response, CancellationToken ct)
    {
        if (response.IsSuccessStatusCode)
            return;

        string? message = null;

        try
        {
            string body = (await response.Content.ReadAsStringAsync(ct)).Trim();

            if (body.Length > 0)
            {
                try
                {
                    using var doc = JsonDocument.Parse(body);

                    if (doc.RootElement.ValueKind == JsonValueKind.Object
                        && doc.RootElement.TryGetProperty("message", out var m))
                    {
                        message = m.GetString();
                    }
                }
                catch (JsonException)
                {
                    message = body;     // тело не JSON: показываем как есть
                }
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // тело не прочиталось: хватит кода статуса
        }

        message = string.IsNullOrWhiteSpace(message)
            ? $"Engine returned {(int)response.StatusCode}"
            : message.Trim();

        throw new HttpRequestException(message, null, response.StatusCode);
    }

    public Task StartAsync(string id, CancellationToken ct) => PostAsync($"/containers/{id}/start", ct);

    public Task RestartAsync(string id, CancellationToken ct) => PostAsync($"/containers/{id}/restart", ct);

    public Task StopAsync(string id, CancellationToken ct) => PostAsync($"/containers/{id}/stop", ct);

    private async Task PostAsync(string path, CancellationToken ct)
    {
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(ct, _lifetime.Token);

        using var response = await _http.PostAsync(path, null, linked.Token);

        // 204 = выполнено, 304 = уже в нужном состоянии
        if (response.StatusCode != HttpStatusCode.NotModified)
            await EnsureSuccessAsync(response, linked.Token);
    }

    /// <summary>Достаёт число по пути из JSON, либо null, если какого-то поля нет.</summary>
    private static double? Num(JsonElement element, params string[] path)
    {
        foreach (string key in path)
        {
            if (element.ValueKind != JsonValueKind.Object || !element.TryGetProperty(key, out element))
                return null;
        }

        return element.ValueKind == JsonValueKind.Number ? element.GetDouble() : null;
    }

    public void Dispose()
    {
        // Сначала отмена: незавершённые запросы заканчиваются чисто, а не обрывом соединения.
        // _lifetime намеренно не освобождается: на него могут ссылаться linked-токены этих запросов.
        _lifetime.Cancel();
        _http.Dispose();
    }
}
