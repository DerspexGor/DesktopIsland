using DesktopIsland.Extensions;
using System.Runtime.Loader;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace DesktopIsland.Services;

/// <summary>Внешнее расширение: то, что известно из manifest.json, без загрузки кода.</summary>
public sealed record PluginInfo(string Id, string Name, string Version, string Folder, string Assembly, string Hash)
{
    public bool Approved => PluginStore.IsApproved(this);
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

    private static readonly string ApprovedPath = Path.Combine(AppPaths.SettingsDirectory, "plugins.json");

    // Загруженная DLL не выгружается: для изменённых файлов нужен перезапуск
    private static readonly Dictionary<string, string> Loaded = [];

    /// <summary>DLL из этой папки уже загружалась и останется в памяти до выхода.</summary>
    public static bool IsInMemory(PluginInfo plugin) => Loaded.ContainsKey(plugin.Folder);

    public static bool NeedsRestart(PluginInfo plugin) =>
        Loaded.TryGetValue(plugin.Folder, out var hash) && hash != plugin.Hash;

    public static List<PluginInfo> Scan()
    {
        var found = new List<PluginInfo>();

        if (!Directory.Exists(Root))
            return found;

        foreach (string folder in Directory.GetDirectories(Root))
        {
            try
            {
                using var doc = JsonDocument.Parse(File.ReadAllText(Path.Combine(folder, "manifest.json")));
                var m = doc.RootElement;
                string Text(string key) => m.GetProperty(key).GetString() ?? "";

                if (m.GetProperty("apiVersion").GetInt32() != ApiVersion)
                    throw new NotSupportedException("Unsupported apiVersion");

                string assembly = Text("assembly");

                // Только имя файла: DLL не может лежать вне своей папки
                if (assembly != Path.GetFileName(assembly) || !File.Exists(Path.Combine(folder, assembly)))
                    throw new FileNotFoundException("Assembly not found", assembly);

                found.Add(new PluginInfo(Text("id"), Text("name"), Text("version"), folder, assembly, HashOf(folder)));
            }
            catch (Exception ex)
            {
                AppLog.Warn($"Extension folder '{Path.GetFileName(folder)}' skipped", ex);
            }
        }

        return found;
    }

    public static bool IsApproved(PluginInfo plugin) =>
        Load().TryGetValue(plugin.Id, out var hash) && hash == plugin.Hash;

    public static void SetApproved(PluginInfo plugin, bool approved)
    {
        var all = Load();

        if (approved)
            all[plugin.Id] = plugin.Hash;
        else
            all.Remove(plugin.Id);

        Directory.CreateDirectory(AppPaths.SettingsDirectory);
        File.WriteAllText(ApprovedPath, JsonSerializer.Serialize(all));
    }

    /// <summary>Загружает DLL и создаёт расширение. Вызывать только для активированных.</summary>
    public static IExtension Create(PluginInfo plugin)
    {
        if (NeedsRestart(plugin))
            throw new InvalidOperationException("Files changed after loading: restart DesktopIsland");

        var assembly = AssemblyLoadContext.Default.LoadFromAssemblyPath(Path.Combine(plugin.Folder, plugin.Assembly));
        Loaded[plugin.Folder] = plugin.Hash;

        var type = assembly.GetExportedTypes().Single(
            t => typeof(IExtension).IsAssignableFrom(t) && !t.IsAbstract);

        var extension = (IExtension)Activator.CreateInstance(type)!;

        if (extension.Id != plugin.Id)
            throw new InvalidOperationException("Extension Id doesn't match manifest.json");

        return extension;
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
