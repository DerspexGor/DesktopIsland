using DesktopIsland.Extensions;
using System.IO.Compression;
using System.Runtime.Loader;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace DesktopIsland.Services;

/// <summary>Проверенный пакет во временной папке. Dispose удаляет её.</summary>
public sealed record PluginPackage(PluginInfo Plugin, string? InstalledVersion, PackageKind Kind, string Staging)
    : IDisposable
{
    public void Dispose() => PluginStore.DeleteStaging(Staging);
}

/// <summary>Расширение из папки: то, что известно из manifest.json, без загрузки кода.</summary>
/// <param name="Problem">null: можно включать. Иначе причина для пользователя.</param>
public sealed record PluginInfo(
    string Id, string Name, string Version, string Folder, string Assembly, string Hash, bool Bundled,
    string? Problem = null, bool Incompatible = false)
{
    /// <summary>Доверие к коду. Включённость хранится отдельно, в settings.json.</summary>
    public bool Approved => Bundled || PluginStore.IsApproved(this);

    public string? Author { get; init; }
    public string? Description { get; init; }
    public Uri? Website { get; init; }

    /// <summary>Путь к SVG внутри папки расширения.</summary>
    public string Icon { get; init; } = ExtensionManifest.DefaultIcon;
}

/// <summary>
/// Внешние расширения из %USERPROFILE%\DesktopIsland\Extensions. DLL загружается только после
/// активации пользователем. Активация привязана к хэшу всех файлов: изменились файлы, нужна заново.
/// </summary>
public static class PluginStore
{
    private const int ApiVersion = 1;

    public static string Root { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "DesktopIsland", "Extensions");

    /// <summary>Официальные расширения из установщика: им доверяем без активации.</summary>
    private static readonly string BundledRoot = Path.Combine(AppContext.BaseDirectory, "Extensions");

    private static readonly string ApprovedPath = Path.Combine(AppPaths.SettingsDirectory, "plugins.json");

    // Загруженная DLL не выгружается. Ключ: Id расширения (он же имя папки)
    private static readonly Dictionary<string, (string Folder, string Hash)> Loaded = [];

    // plugins.json читается один раз, дальше меняется только через SetApproved
    private static Dictionary<string, string>? _approved;

    private static Dictionary<string, string> Approvals => _approved ??= Load();

    // Зависимости расширения (NuGet) лежат в его папке: Default ALC сам их там не ищет
    static PluginStore() => AssemblyLoadContext.Default.Resolving += ResolveDependency;

    /// <summary>DLL расширения уже загружалась и останется в памяти до выхода.</summary>
    public static bool IsInMemory(PluginInfo plugin) => Loaded.ContainsKey(plugin.Id);

    public static bool NeedsRestart(PluginInfo plugin) =>
        Loaded.TryGetValue(plugin.Id, out var loaded) && loaded.Hash != plugin.Hash;

    public static List<PluginInfo> Scan()
    {
        var found = new List<PluginInfo>();

        ScanRoot(BundledRoot, bundled: true, found);   // первым: папка пользователя не подменяет официальное
        ScanRoot(Root, bundled: false, found);

        return found;
    }

    /// <summary>Id → почему не удалось загрузить в этом запуске. UI-поток.</summary>
    public static Dictionary<string, string> LoadErrors { get; } = [];

    private static void ScanRoot(string root, bool bundled, List<PluginInfo> found)
    {
        if (!Directory.Exists(root))
            return;

        foreach (string folder in Directory.GetDirectories(root))
        {
            if (Path.GetFileName(folder).StartsWith('.'))
                continue;

            // В папке приложения лежат и ресурсы встроенных расширений, без manifest.json
            if (bundled && !File.Exists(Path.Combine(folder, "manifest.json")))
                continue;

            try
            {
                string name = Path.GetFileName(folder).ToLowerInvariant();
                var manifest = ExtensionManifest.Read(
                    File.ReadAllText(Path.Combine(folder, "manifest.json")), name, out var failure)
                    ?? throw new InvalidDataException(failure);

                // Одна папка на один Id: по нему активация, загрузка и настройки
                if (manifest.Id != name)
                    throw new InvalidDataException($"Folder name must match the Id '{manifest.Id}'");

                if (found.Any(p => p.Id == manifest.Id))
                    throw new InvalidOperationException($"Id '{manifest.Id}' is taken by a bundled extension");

                found.Add(ToInfo(manifest, folder, bundled));
            }
            catch (Exception ex)
            {
                AppLog.Warn($"Extension folder '{Path.GetFileName(folder)}' skipped", ex);
            }
        }
    }

    private static PluginInfo ToInfo(ExtensionManifest manifest, string folder, bool bundled)
    {
        string? incompatible = manifest.CompatibilityProblem(ApiVersion, SemVer.FromVersion(AppInfo.Version));

        string? problem = incompatible
            ?? (manifest.Errors.Count > 0 ? string.Join("; ", manifest.Errors)
            : !File.Exists(Path.Combine(folder, manifest.Assembly)) ? $"Assembly not found: {manifest.Assembly}"
            : null);

        return new PluginInfo(manifest.Id, manifest.Name, manifest.Version?.ToString() ?? "", folder,
            manifest.Assembly, HashOf(folder), bundled, problem, incompatible is not null)
        {
            Author = manifest.Author,
            Description = manifest.Description,
            Website = manifest.Website,
            Icon = manifest.Icon
        };
    }

    public static bool IsApproved(PluginInfo plugin) =>
        Approvals.TryGetValue(plugin.Id, out var hash) && hash == plugin.Hash;

    public static void SetApproved(PluginInfo plugin, bool approved)
    {
        var all = new Dictionary<string, string>(Approvals);

        if (approved)
            all[plugin.Id] = plugin.Hash;
        else
            all.Remove(plugin.Id);

        Directory.CreateDirectory(AppPaths.SettingsDirectory);
        File.WriteAllText(ApprovedPath, JsonSerializer.Serialize(all));
        _approved = all;    // только после успешной записи
    }

    /// <summary>Загружает DLL и создаёт расширение. Вызывать только для активированных.</summary>
    public static IExtension Create(PluginInfo plugin)
    {
        if (NeedsRestart(plugin))
            throw new InvalidOperationException("Files changed after loading: restart DesktopIsland");

        var assembly = AssemblyLoadContext.Default.LoadFromAssemblyPath(Path.Combine(plugin.Folder, plugin.Assembly));
        PluginXamlResources.Register(assembly, plugin.Folder);
        Loaded[plugin.Id] = (plugin.Folder, plugin.Hash);     // до GetExportedTypes: там нужны зависимости

        var type = assembly.GetExportedTypes().Single(
            t => typeof(IExtension).IsAssignableFrom(t) && !t.IsAbstract);

        var extension = (IExtension)Activator.CreateInstance(type)!;

        if (extension.Id != plugin.Id)
            throw new InvalidOperationException("Extension Id doesn't match manifest.json");

        return extension;
    }

    private static System.Reflection.Assembly? ResolveDependency(
        AssemblyLoadContext context, System.Reflection.AssemblyName name)
    {
        foreach (var (folder, _) in Loaded.Values.ToArray())
        {
            string path = Path.Combine(folder, name.Name + ".dll");

            if (File.Exists(path))
                return context.LoadFromAssemblyPath(path);
        }

        return null;
    }

    /// <summary>
    /// Распаковывает ZIP во временную папку и проверяет пакет. Установленные файлы не трогает:
    /// это делает Commit. Ошибка пакета: InvalidDataException с причиной для пользователя.
    /// </summary>
    public static PluginPackage PreparePackage(string zipPath)
    {
        if (string.IsNullOrWhiteSpace(zipPath) || !File.Exists(zipPath))
            throw new FileNotFoundException("ZIP file not found", zipPath);

        Directory.CreateDirectory(Root);
        string staging = Path.GetFullPath(Path.Combine(Root, $".install-{Guid.NewGuid():N}"));

        try
        {
            Directory.CreateDirectory(staging);
            Extract(zipPath, staging);

            return Check(staging);

        }
        catch
        {
            DeleteStaging(staging);
            throw;
        }
    }

    public static ExtensionOperations Operations { get; } = new(Root, AppPaths.DataRoot);

    /// <summary>
    /// Ставит подготовленный пакет. false: расширение в памяти, замена произойдёт при перезапуске.
    /// Установленное остаётся выключенным: доверие привязано к хэшу прежних файлов.
    /// </summary>
    public static bool Commit(PluginPackage package)
    {
        string id = package.Plugin.Id;
        Operations.ScheduleInstall(id, package.Plugin.Folder, package.InstalledVersion);
        return TryRunNow(id);
    }

    /// <summary>false: расширение в памяти, удаление произойдёт при перезапуске.</summary>
    public static bool Uninstall(PluginInfo plugin, bool deleteData)
    {
        Operations.ScheduleUninstall(plugin.Id, plugin.Version, deleteData);
        return TryRunNow(plugin.Id);
    }

    /// <summary>Копия backup проверяется так же, как ZIP. Повреждённая: исключение, файлы не тронуты.</summary>
    public static PluginPackage PrepareRestore(string id, string backupFolder)
    {
        Directory.CreateDirectory(Root);
        string staging = Path.GetFullPath(Path.Combine(Root, $".install-{Guid.NewGuid():N}"));

        try
        {
            foreach (string file in Directory.GetFiles(backupFolder, "*", SearchOption.AllDirectories))
            {
                string target = Path.Combine(staging, Path.GetRelativePath(backupFolder, file));
                Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                File.Copy(file, target);
            }

            var package = Check(staging);

            return package.Plugin.Id == id
                ? package
                : throw new InvalidDataException("The backup belongs to another extension");
        }
        catch
        {
            DeleteStaging(staging);
            throw;
        }
    }

    /// <summary>
    /// Запуск приложения, до Scan: доделывает отложенные и прерванные операции.
    /// Настройки обновляет вызывающий, затем вызывает Finish.
    /// </summary>
    public static List<ExtensionOperation> ApplyPending()
    {
        var done = new List<ExtensionOperation>();

        try
        {
            if (Directory.Exists(Root))
            {
                foreach (string staging in Directory.GetDirectories(Root, ".install-*"))
                    DeleteStaging(staging);
            }

            foreach (var op in Operations.All)
            {
                try
                {
                    Operations.Execute(op);
                    done.Add(op);
                }
                catch (Exception ex)
                {
                    // Остаётся в журнале: повторим при следующем запуске
                    AppLog.Warn($"Extension '{op.Id}': pending {op.Kind} failed", ex);
                }
            }
        }
        catch (Exception ex)
        {
            AppLog.Warn("Couldn't apply pending extension operations", ex);
        }

        return done;
    }

    public static void Finish(ExtensionOperation op)
    {
        if (op.Kind == OperationKind.Uninstall && Approvals.ContainsKey(op.Id))
            SetApproved(new PluginInfo(op.Id, "", "", "", "", "", Bundled: false), false);

        Operations.Complete(op.Id);
        LoadErrors.Remove(op.Id);
    }

    private static bool TryRunNow(string id)
    {
        if (Loaded.ContainsKey(id))
            return false;

        var op = Operations.Find(id)!;

        try
        {
            Operations.Execute(op);
        }
        catch
        {
            Operations.Cancel(id);      // пользователь увидит ошибку сразу: не оставляем отложенной
            throw;
        }

        // Удаление завершает вызывающий (настройки), установке настройки не нужны
        if (op.Kind == OperationKind.Install)
            Finish(op);

        return true;
    }

    internal static void DeleteStaging(string staging)
    {
        try
        {
            if (Directory.Exists(staging))
                Directory.Delete(staging, recursive: true);
        }
        catch (Exception ex)
        {
            AppLog.Warn("Couldn't delete the temporary install folder", ex);
        }
    }

    // Только то, что разрешится при загрузке: сборки .NET и приложения, уже лежащие рядом с ним
    private static bool IsProvidedByApp(string name) =>
        TrustedAssemblies.Value.Contains(name)
        || File.Exists(Path.Combine(AppContext.BaseDirectory, name + ".dll"));

    private static readonly Lazy<HashSet<string>> TrustedAssemblies = new(() =>
        ((string?)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES") ?? "")
            .Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries)
            .Select(p => Path.GetFileNameWithoutExtension(p))
            .ToHashSet(StringComparer.OrdinalIgnoreCase));

    private static PluginPackage Check(string staging)
    {
        var plugin = ReadInstalledManifest(FindManifestRoot(staging));

        if (PackageCheck.AssemblyProblem(plugin.Folder, plugin.Assembly, IsProvidedByApp) is { } problem)
            throw new InvalidDataException(problem);

        var existing = Scan().Where(p => p.Id == plugin.Id).ToList();

        if (existing.Any(p => p.Bundled))
            throw new InvalidOperationException($"Id '{plugin.Id}' is reserved by an official extension");

        var installed = existing.FirstOrDefault();
        var kind = PackageCheck.Kind(installed?.Version, plugin.Version, installed?.Problem is not null);

        return new PluginPackage(plugin, installed?.Version, kind, staging);
    }

    private static void Extract(string zipPath, string stagingRoot)
    {
        using var archive = ZipFile.OpenRead(zipPath);

        foreach (var entry in archive.Entries)
        {
            string relative = entry.FullName.Replace('\\', '/');

            if (relative.Length == 0)
                continue;

            if (relative.StartsWith('/')
                || Path.IsPathRooted(relative)
                || relative.Any(c => c == ':'))
                throw new InvalidDataException("Unsafe archive path");

            var segments = relative.Split('/', StringSplitOptions.RemoveEmptyEntries);

            if (segments.Any(s => s is ".." or "."))
                throw new InvalidDataException("Unsafe archive path");

            string destination = Path.GetFullPath(
                Path.Combine(stagingRoot, relative.Replace('/', Path.DirectorySeparatorChar)));
            string relativeDestination = Path.GetRelativePath(stagingRoot, destination);

            if (relativeDestination.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal)
                || relativeDestination == ".."
                || Path.IsPathRooted(relativeDestination))
                throw new InvalidDataException("Archive path escapes the staging folder");

            if (relative.EndsWith('/'))
            {
                Directory.CreateDirectory(destination);
                continue;
            }

            Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
            entry.ExtractToFile(destination, overwrite: false);
        }
    }

    private static string FindManifestRoot(string stagingRoot)
    {
        string rootManifest = Path.Combine(stagingRoot, "manifest.json");

        if (File.Exists(rootManifest))
            return stagingRoot;

        var manifests = Directory.GetFiles(stagingRoot, "manifest.json", SearchOption.AllDirectories);

        if (manifests.Length != 1)
            throw new InvalidDataException("ZIP must contain exactly one manifest.json");

        return Path.GetDirectoryName(manifests[0])!;
    }

    private static PluginInfo ReadInstalledManifest(string folder)
    {
        var manifest = ExtensionManifest.Read(
            File.ReadAllText(Path.Combine(folder, "manifest.json")), null, out var failure)
            ?? throw new InvalidDataException(failure);

        var plugin = ToInfo(manifest, folder, bundled: false);

        return plugin.Problem is null ? plugin : throw new InvalidDataException(plugin.Problem);
    }

    private static Dictionary<string, string> Load()
    {
        try
        {
            return JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(ApprovedPath)) ?? [];
        }
        catch (Exception)
        {
            return [];      // нет файла или он испорчен: ничего не активировано
        }
    }

    private static string HashOf(string folder)
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);

        foreach (string file in Directory.GetFiles(folder, "*", SearchOption.AllDirectories).Order(StringComparer.Ordinal))
        {
            byte[] content = File.ReadAllBytes(file);
            hash.AppendData(Encoding.UTF8.GetBytes($"{Path.GetRelativePath(folder, file)}\n{content.Length}\n"));
            hash.AppendData(content);
        }

        return Convert.ToHexString(hash.GetHashAndReset());
    }
}
