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

/// <summary>Минимальный клиент Docker Engine API поверх именованного канала.</summary>
public sealed partial class DockerClient : IDisposable
{
    // Канал, который использует docker CLI (docker context inspect)
    private const string PipeName = "dockerDesktopLinuxEngine";
    private const string ProjectLabel = "com.docker.compose.project";
    private const string ServiceLabel = "com.docker.compose.service";
    private const string NumberLabel = "com.docker.compose.container-number";

    /// <summary>Есть ли сейчас канал движка. Нет канала: Docker не запущен, запрос слать не нужно.</summary>
    public static bool IsEngineAvailable() => File.Exists(@"\\.\pipe\" + PipeName);

    private readonly HttpClient _http;

    public DockerClient()
    {
        var handler = new SocketsHttpHandler
        {
            ConnectCallback = async (_, ct) =>
            {
                var pipe = new NamedPipeClientStream(
                    ".", PipeName, PipeDirection.InOut, PipeOptions.Asynchronous);

                try
                {
                    await pipe.ConnectAsync(2000, ct);
                    return pipe;
                }
                catch
                {
                    await pipe.DisposeAsync();
                    throw;
                }
            }
        };

        _http = new HttpClient(handler)
        {
            BaseAddress = new Uri("http://localhost"), // хост не используется, запрос идёт в канал
            Timeout = TimeSpan.FromSeconds(30)         // stop контейнера может занять до ~10 с
        };
    }

    public async Task<List<ContainerInfo>> GetContainersAsync(CancellationToken ct)
    {
        using var response = await _http.GetAsync("/containers/json?all=true", ct);
        response.EnsureSuccessStatusCode();

        await using var stream = await response.Content.ReadAsStreamAsync(ct);
        using var doc = await JsonDocument.ParseAsync(stream, cancellationToken: ct);

        var result = new List<ContainerInfo>();

        foreach (var c in doc.RootElement.EnumerateArray())
        {
            string id = c.GetProperty("Id").GetString()!;

            var names = c.GetProperty("Names");
            string name = names.GetArrayLength() > 0
                ? names[0].GetString()!.TrimStart('/')
                : id[..12];

            string state = c.GetProperty("State").GetString() ?? "";
            string status = c.GetProperty("Status").GetString() ?? "";

            string? project = null, service = null, number = null;

            if (c.TryGetProperty("Labels", out var labels) && labels.ValueKind == JsonValueKind.Object)
            {
                project = Label(labels, ProjectLabel);
                service = Label(labels, ServiceLabel);
                number = Label(labels, NumberLabel);
            }

            result.Add(new ContainerInfo(id, name, state, status, project, service, number));
        }

        return result;
    }

    private static string? Label(JsonElement labels, string key) =>
        labels.TryGetProperty(key, out var v) && v.GetString() is { Length: > 0 } s ? s : null;

    /// <summary>Один ответ занимает ~1–2 с: Docker ждёт два цикла измерения, чтобы посчитать CPU.</summary>
    public async Task<ContainerStats> GetStatsAsync(string id, CancellationToken ct)
    {
        using var response = await _http.GetAsync($"/containers/{id}/stats?stream=false", ct);
        response.EnsureSuccessStatusCode();

        await using var stream = await response.Content.ReadAsStreamAsync(ct);
        using var doc = await JsonDocument.ParseAsync(stream, cancellationToken: ct);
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

    public Task StartAsync(string id, CancellationToken ct) => PostAsync($"/containers/{id}/start", ct);

    public Task StopAsync(string id, CancellationToken ct) => PostAsync($"/containers/{id}/stop", ct);

    private async Task PostAsync(string path, CancellationToken ct)
    {
        using var response = await _http.PostAsync(path, null, ct);

        // 204 = выполнено, 304 = уже в нужном состоянии
        if (response.StatusCode != HttpStatusCode.NotModified)
            response.EnsureSuccessStatusCode();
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

    public void Dispose() => _http.Dispose();
}