using DesktopIsland.Services;

namespace DesktopIsland.Extensions;

public static class ExtensionRegistry
{
    /// <summary>Расширения из самого приложения: создаются всегда, включённость только в настройках.</summary>
    public static IEnumerable<string> BuiltInIds
    {
        get
        {
#if DEBUG
            yield return "playground";
#else
            yield break;
#endif
        }
    }

    /// <summary>
    /// Создаёт расширения. Сбой конструктора или неверный Id одного расширения не мешает остальным:
    /// оно пропускается, причина пишется в общий лог.
    /// </summary>
    public static List<IExtension> GetAll(IEnumerable<PluginInfo> plugins)
    {
        var all = new List<IExtension>();

#if DEBUG
        Add(all, "playground", () => new Playground.Extension());
#endif

        // Все внешние расширения загружаются через PluginStore, включая официальные.
        foreach (var plugin in plugins)
            Add(all, plugin.Id, () => PluginStore.Create(plugin));

        return all;
    }

    private static void Add(List<IExtension> all, string name, Func<IExtension> create)
    {
        IExtension extension;
        string? id;

        try
        {
            extension = create();
            id = extension.Id;
        }
        catch (Exception ex)
        {
            AppLog.Error($"Extension '{name}' couldn't be created; skipped", ex);
            PluginStore.LoadErrors[name] = ex.Message;
            return;
        }

        // Id попадает в имя файла лога, префикс ключей сигналов и settings.json
        if (!ExtensionManifest.IsValidId(id))
        {
            AppLog.Error($"Extension '{name}' has an invalid Id '{id}' (a-z, 0-9, '-', up to 32 characters); skipped");
            Release(extension);
            return;
        }

        if (all.Any(e => e.Id == id))
        {
            AppLog.Error($"Extension '{name}' duplicates the Id '{id}'; skipped");
            Release(extension);
            return;
        }

        all.Add(extension);
    }

    private static void Release(IExtension extension)
    {
        try { (extension as IDisposable)?.Dispose(); }
        catch { }
    }
}
