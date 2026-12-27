using DesktopIsland.Services;

namespace DesktopIsland.Extensions;

public static class ExtensionRegistry
{
    /// <summary>
    /// Создаёт расширения. Сбой конструктора или неверный Id одного расширения не мешает остальным:
    /// оно пропускается, причина пишется в общий лог.
    /// </summary>
    public static List<IExtension> GetAll()
    {
        var all = new List<IExtension>();

#if DEBUG
        Add(all, "playground", () => new Playground.Extension());
#endif
        Add(all, "music", () => new Music.Extension());
        Add(all, "docker", () => new Docker.Extension());

        // Внешние: код загружается только у активированных
        foreach (var plugin in PluginStore.Scan().Where(p => p.Approved))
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
            return;
        }

        // Id попадает в имя файла лога, префикс ключей сигналов и settings.json
        if (!IsValidId(id))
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

    private static bool IsValidId(string? id) =>
        id is { Length: > 0 and <= 32 }
        && id[0] != '-'
        && id.All(c => c is >= 'a' and <= 'z' or >= '0' and <= '9' or '-');

    private static void Release(IExtension extension)
    {
        try { (extension as IDisposable)?.Dispose(); }
        catch { }
    }
}
