using DesktopIsland.Extensions;
using System.IO.Compression;
using System.Runtime.Loader;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace DesktopIsland.Services;

/// <summary>Внешнее расширение: то, что известно из manifest.json, без загрузки кода.</summary>
public sealed record PluginInfo(string Id, string Name, string Version, string Folder, string Assembly, string Hash, bool Bundled)
{
    public bool Approved => Bundled || PluginStore.IsApproved(this);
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
                using var doc = JsonDocument.Parse(File.ReadAllText(Path.Combine(folder, "manifest.json")));
                var m = doc.RootElement;
                string Text(string key) => m.GetProperty(key).GetString() ?? "";

                if (m.GetProperty("apiVersion").GetInt32() != ApiVersion)
                    throw new NotSupportedException("Unsupported apiVersion");

                string id = Text("id");

                // Одна папка на один Id: по нему активация, загрузка и настройки
                if (!string.Equals(Path.GetFileName(folder), id, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException($"Folder name must match the Id '{id}'");

                string assembly = Text("assembly");

                // Только имя файла: DLL не может лежать вне своей папки
                if (assembly != Path.GetFileName(assembly) || !File.Exists(Path.Combine(folder, assembly)))
                    throw new FileNotFoundException("Assembly not found", assembly);

                if (found.Any(p => p.Id == id))
                    throw new InvalidOperationException($"Id '{id}' is taken by a bundled extension");

                found.Add(new PluginInfo(id, Text("name"), Text("version"), folder, assembly, HashOf(folder), bundled));
            }
            catch (Exception ex)
            {
                AppLog.Warn($"Extension folder '{Path.GetFileName(folder)}' skipped", ex);
            }
        }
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
    /// Извлекает ZIP во временную папку, проверяет manifest и безопасные пути,
    /// затем атомарно заменяет папку пользователя с тем же Id.
    /// </summary>
    public static PluginInfo InstallZip(string zipPath)
    {
        if (string.IsNullOrWhiteSpace(zipPath) || !File.Exists(zipPath))
            throw new FileNotFoundException("ZIP file not found", zipPath);

        Directory.CreateDirectory(Root);
        string staging = Path.Combine(Root, $".install-{Guid.NewGuid():N}");
        string stagingRoot = Path.GetFullPath(staging);

        try
        {
            Directory.CreateDirectory(stagingRoot);

            using (var archive = ZipFile.OpenRead(zipPath))
            {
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

                    if (relativeDestination.StartsWith(".." + Path.DirectorySeparatorChar,
                            StringComparison.Ordinal)
                        || relativeDestination == ".."
                        || Path.IsPathRooted(relativeDestination))
                        throw new InvalidDataException("Archive path escapes the staging folder");

                    if (entry.FullName.EndsWith('/') || entry.FullName.EndsWith('\\'))
                    {
                        Directory.CreateDirectory(destination);
                        continue;
                    }

                    Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
                    entry.ExtractToFile(destination, overwrite: false);
                }
            }

            string candidate = FindManifestRoot(stagingRoot);
            var plugin = ReadInstalledManifest(candidate);

            if (Scan().Any(p => p.Bundled && p.Id == plugin.Id))
                throw new InvalidOperationException($"Id '{plugin.Id}' is reserved by an official extension");

            if (Loaded.ContainsKey(plugin.Id))
                throw new InvalidOperationException("This extension is already loaded; restart DesktopIsland before updating it");

            string destinationFolder = Path.Combine(Root, plugin.Id);
            string backup = Path.Combine(Root, $".backup-{Guid.NewGuid():N}");

            if (Directory.Exists(destinationFolder))
            {
                Directory.Move(destinationFolder, backup);

                try
                {
                    Directory.Move(candidate, destinationFolder);
                }
                catch
                {
                    if (Directory.Exists(destinationFolder))
                        Directory.Delete(destinationFolder, recursive: true);

                    Directory.Move(backup, destinationFolder);
                    throw;
                }

                if (Directory.Exists(backup))
                    Directory.Delete(backup, recursive: true);
            }
            else
            {
                Directory.Move(candidate, destinationFolder);
            }

            var installed = Scan().Single(p => !p.Bundled && p.Id == plugin.Id);
            SetApproved(installed, false);
            return installed;
        }
        finally
        {
            if (Directory.Exists(stagingRoot))
                Directory.Delete(stagingRoot, recursive: true);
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
        try
        {
            using var doc = JsonDocument.Parse(File.ReadAllText(Path.Combine(folder, "manifest.json")));
            var m = doc.RootElement;

            if (m.GetProperty("apiVersion").GetInt32() != ApiVersion)
                throw new NotSupportedException("Unsupported apiVersion");

            string id = m.GetProperty("id").GetString() ?? "";
            string name = m.GetProperty("name").GetString() ?? "";
            string version = m.GetProperty("version").GetString() ?? "";
            string assembly = m.GetProperty("assembly").GetString() ?? "";

            if (id.Length == 0 || id.Length > 32 || id[0] == '-'
                || id.Any(c => !((c >= 'a' && c <= 'z') || (c >= '0' && c <= '9') || c == '-')))
                throw new InvalidDataException("Invalid extension Id");

            if (name.Length == 0 || version.Length == 0)
                throw new InvalidDataException("Manifest name and version are required");

            if (assembly != Path.GetFileName(assembly)
                || assembly.Length == 0
                || !File.Exists(Path.Combine(folder, assembly)))
                throw new InvalidDataException("Manifest assembly is missing or unsafe");

            return new PluginInfo(id, name, version, folder, assembly, HashOf(folder), Bundled: false);
        }
        catch (Exception ex) when (ex is not InvalidOperationException)
        {
            throw new InvalidDataException("Invalid plugin manifest", ex);
        }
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
