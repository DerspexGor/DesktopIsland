using DesktopIsland.Extensions;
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
