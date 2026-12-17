using System.ComponentModel;
using System.Diagnostics;
using System.Text;
using System.Text.Json;

namespace DesktopIsland.Extensions.Docker;

/// <summary>docker CLI не найден: не установлен или его нет в PATH.</summary>
internal sealed class DockerCliNotFoundException()
    : Exception("Docker CLI not found");

/// <summary>docker завершился с ненулевым кодом. Message: stderr, а если он пуст, то код выхода.</summary>
internal sealed class DockerCliException(int exitCode, string message) : Exception(message)
{
    public int ExitCode { get; } = exitCode;
}

/// <summary>
/// Запуск docker CLI: поиск docker.exe, таймаут, убийство дерева процессов, stdout/stderr.
/// </summary>
internal static class DockerCli
{
    private static readonly TimeSpan Timeout = TimeSpan.FromMinutes(3);

    private static string? _path;

    /// <summary>docker.exe найден. Дёшево: кэш плюс File.Exists, поиск только пока CLI не найден.</summary>
    public static bool IsInstalled() => Locate() is not null;

    // Docker Desktop (не привязаны к context: этап 3)
    public static Task StartEngineAsync(CancellationToken ct) =>
        RunAsync(["desktop", "start"], Timeout, ct);

    public static Task StopEngineAsync(CancellationToken ct) =>
        RunAsync(["desktop", "stop"], Timeout, ct);

    // Compose-проекты: тот же context, что и у Engine API
    public static Task StartProjectAsync(string project, string context, CancellationToken ct) =>
        RunAsync(["--context", context, "compose", "-p", project, "start", "--wait"], Timeout, ct);

    public static Task StopProjectAsync(string project, string context, CancellationToken ct) =>
        RunAsync(["--context", context, "compose", "-p", project, "stop"], Timeout, ct);

    // ───────────── Поиск CLI ─────────────

    private static readonly TimeSpan NotFoundRetry = TimeSpan.FromSeconds(15);
    private static DateTime _notFoundAt = DateTime.MinValue;

    private static string? Locate()
    {
        if (_path is not null && File.Exists(_path))
            return _path;

        // Не найден: поиск (PATH, реестр, проверки файлов на UI-потоке) не чаще раза в NotFoundRetry,
        // иначе без Docker он повторялся бы на каждом тике опроса
        if (_path is null && DateTime.UtcNow - _notFoundAt < NotFoundRetry)
            return null;

        _path = FindInPath() ?? FindInDefaultInstall();
        _notFoundAt = _path is null ? DateTime.UtcNow : DateTime.MinValue;
        return _path;
    }

    // PATH процесса фиксируется при его старте: если Docker поставили после входа в систему,
    // там его нет. Поэтому смотрим ещё и актуальный PATH из реестра (машина и пользователь).
    private static string? FindInPath()
    {
        var dirs = new[]
        {
            Environment.GetEnvironmentVariable("PATH"),
            Environment.GetEnvironmentVariable("PATH", EnvironmentVariableTarget.Machine),
            Environment.GetEnvironmentVariable("PATH", EnvironmentVariableTarget.User)
        }
        .Where(p => !string.IsNullOrWhiteSpace(p))
        .SelectMany(p => Environment.ExpandEnvironmentVariables(p!).Split(';', StringSplitOptions.RemoveEmptyEntries))
        .Select(d => d.Trim().Trim('"'))
        .Distinct(StringComparer.OrdinalIgnoreCase);

        foreach (string dir in dirs)
        {
            try
            {
                string candidate = Path.Combine(dir, "docker.exe");
                if (File.Exists(candidate))
                    return candidate;
            }
            catch (ArgumentException)
            {
                // некорректный путь в PATH
            }
        }

        return null;
    }

    private static string? FindInDefaultInstall()
    {
        string candidate = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
            "Docker", "Docker", "resources", "bin", "docker.exe");

        return File.Exists(candidate) ? candidate : null;
    }

    // ───────────── Запуск ─────────────

    private static Process StartProcess(string path, string[] args, bool redirectInput = false)
    {
        var info = new ProcessStartInfo(path)
        {
            CreateNoWindow = true,
            UseShellExecute = false,
            RedirectStandardInput = redirectInput,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8
        };

        // Подсказки CLI («What's next…») попадают в stderr и засоряют текст ошибки
        info.Environment["DOCKER_CLI_HINTS"] = "false";

        foreach (string arg in args)
            info.ArgumentList.Add(arg);

        try
        {
            return Process.Start(info)
                ?? throw new InvalidOperationException("docker process failed to start");
        }
        catch (Win32Exception ex) when (ex.NativeErrorCode is 2 or 3)
        {
            _path = null;   // файл исчез между поиском и запуском
            throw new DockerCliNotFoundException();
        }
    }

    /// <summary>Возвращает stdout. Ненулевой код выхода: DockerCliException, таймаут: TimeoutException.</summary>
    private static async Task<string> RunAsync(
        string[] args,
        TimeSpan timeout,
        CancellationToken ct)
    {
        string path = Locate() ?? throw new DockerCliNotFoundException();

        Debug.WriteLine($"docker {string.Join(' ', args)}");

        using var process = StartProcess(path, args);

        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        cts.CancelAfter(timeout);

        // Оба потока читаем сразу: иначе заполненный буфер блокирует docker
        var stdout = process.StandardOutput.ReadToEndAsync(CancellationToken.None);
        var stderr = process.StandardError.ReadToEndAsync(CancellationToken.None);

        try
        {
            await process.WaitForExitAsync(cts.Token);
        }
        catch (OperationCanceledException)
        {
            try { process.Kill(true); } catch { }

            if (ct.IsCancellationRequested)
                throw;      // отмену запросили снаружи

            throw new TimeoutException($"Docker CLI operation timed out after {timeout.TotalSeconds:0} s");
        }

        string output = await stdout;
        string error = (await stderr).Trim();

        if (process.ExitCode != 0)
        {
            throw new DockerCliException(
                process.ExitCode,
                error.Length > 0 ? error : $"docker exited with code {process.ExitCode}");
        }

        return output;
    }

    private static readonly TimeSpan QueryTimeout = TimeSpan.FromSeconds(15);

    /// <summary>
    /// Context и endpoint его Engine. name = null: активный (с учётом DOCKER_CONTEXT, DOCKER_HOST и config.json).
    /// Единственная точка, откуда приложение берёт context.
    /// </summary>
    public static async Task<DockerEndpoint> GetContextAsync(string? name, CancellationToken ct)
    {
        string[] args = name is null ? ["context", "inspect"] : ["context", "inspect", name];
        return DockerEndpoint.FromInspect(await RunAsync(args, QueryTimeout, ct));
    }

    /// <summary>
    /// Процесс `docker --context X system dial-stdio`: его stdin/stdout это соединение с Engine этого context.
    /// Явное имя context гарантирует тот же Engine, что и у Compose.
    /// </summary>
    public static Process StartDialStdio(string context)
    {
        string path = Locate() ?? throw new DockerCliNotFoundException();
        return StartProcess(path, ["--context", context, "system", "dial-stdio"], redirectInput: true);
    }

    /// <summary>Время изменения config.json: `docker context use` его переписывает. Это лишь подсказка, не единственный признак.</summary>
    public static DateTime ConfigStamp()
    {
        string dir = Environment.GetEnvironmentVariable("DOCKER_CONFIG") is { Length: > 0 } custom
            ? custom
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".docker");

        try { return File.GetLastWriteTimeUtc(Path.Combine(dir, "config.json")); }
        catch { return DateTime.MinValue; }
    }

    // ───────────── Интеграция с Docker Desktop (необязательная) ─────────────

    private static readonly TimeSpan DesktopProbeRetry = TimeSpan.FromSeconds(60);

    private static bool _desktopCli;
    private static string? _desktopProbedFor;                      // docker.exe, для которого сделана проба
    private static DateTime _desktopProbedAt = DateTime.MinValue;

    /// <summary>
    /// Выполняется ли `docker desktop`. Положительный результат кэшируется, отрицательный перепроверяется раз в минуту.
    /// Вызывается из опроса (под его блокировкой), поэтому гонок нет.
    /// </summary>
    public static async Task<bool> HasDesktopCliAsync(ILogger log, CancellationToken ct)
    {
        string? path = Locate();

        if (path is null)
            return false;

        bool fresh = _desktopProbedFor == path
            && (_desktopCli || DateTime.UtcNow - _desktopProbedAt < DesktopProbeRetry);

        if (fresh)
            return _desktopCli;

        bool ok;

        try
        {
            await RunAsync(["desktop", "version"], QueryTimeout, ct);
            ok = true;
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            // Проба повторяется раз в минуту: пишем первый сбой и смену результата, а не каждую пробу
            if (_desktopProbedFor != path || _desktopCli)
                log.Warn("docker desktop version failed; Docker Desktop control is unavailable", ex);

            ok = false;
        }

        _desktopCli = ok;
        _desktopProbedFor = path;
        _desktopProbedAt = DateTime.UtcNow;
        return ok;
    }

    /// <summary>
    /// Состояние Docker Desktop из `docker desktop status --format json`: "running", "paused" и т. д.
    /// null, если определить не удалось.
    /// </summary>
    public static async Task<string?> GetDesktopStatusAsync(ILogger log, CancellationToken ct)
    {
        try
        {
            string json = await RunAsync(["desktop", "status", "--format", "json"], QueryTimeout, ct);
            using var doc = JsonDocument.Parse(json);

            return doc.RootElement.TryGetProperty("Status", out var status) ? status.GetString() : null;
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            log.Warn("docker desktop status failed", ex, throttleKey: "docker-desktop-status");
            return null;
        }
    }
}
