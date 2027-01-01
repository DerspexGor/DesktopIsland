using System.Text.Json;

namespace DesktopIsland.Services;

/// <summary>settings.json в LocalAppData. Любое изменение сохраняется сразу и поднимает Changed. UI-поток.</summary>
public sealed class SettingsService
{
    private static readonly string Dir = AppPaths.SettingsDirectory;
    private static readonly string FilePath = Path.Combine(Dir, "settings.json");
    private bool _canSave = true;

    public AppSettings Current { get; }

    public event Action? Changed;

    /// <summary>Не удалось записать файл: UI показывает ошибку, настройки в памяти остаются.</summary>
    public event Action<Exception>? SaveFailed;

    public SettingsService(IEnumerable<string> extensionIds)
    {
        Current = Load(out bool unreadable, out bool incompatible);
        _canSave = !incompatible;

        // Новые расширения дописываются в конец с настройками по умолчанию.
        // Неизвестные Id не удаляем: например, Playground есть только в DEBUG, а порядок терять не надо.
        foreach (string id in extensionIds)
            Ensure(id);

        // Не перезаписываем недоступный или созданный более новой версией файл.
        if (!unreadable && _canSave)
            Save();
    }

    public ExtensionSettings For(string extensionId) =>
        Current.Extensions.First(e => e.Id == extensionId);

    /// <summary>Добавляет настройки расширению: прежние из Removed или по умолчанию.</summary>
    public void Ensure(string extensionId)
    {
        if (Current.Extensions.Any(e => e.Id == extensionId))
            return;

        var removed = Current.Removed.FirstOrDefault(e => e.Id == extensionId);
        Current.Removed.RemoveAll(e => e.Id == extensionId);
        Current.Extensions.Add(removed ?? new ExtensionSettings { Id = extensionId });
    }

    /// <summary>Расширение удалено. keep: настройки уходят в Removed, иначе стираются.</summary>
    public void Forget(string extensionId, bool keep) => Update(settings =>
    {
        var entry = settings.Extensions.FirstOrDefault(e => e.Id == extensionId);
        settings.Extensions.RemoveAll(e => e.Id == extensionId);

        if (!keep)
            settings.Removed.RemoveAll(e => e.Id == extensionId);
        else if (entry is not null)
        {
            settings.Removed.RemoveAll(e => e.Id == extensionId);
            settings.Removed.Add(entry);
        }
    });

    public void Update(Action<AppSettings> change)
    {
        change(Current);
        Save();
        Changed?.Invoke();
    }

    private static AppSettings Load(out bool unreadable, out bool incompatible)
    {
        unreadable = false;
        incompatible = false;

        try
        {
            if (!File.Exists(FilePath))
                return new AppSettings();

            var settings = JsonSerializer.Deserialize(
                File.ReadAllText(FilePath),
                SettingsJsonContext.Default.AppSettings
            ) ?? throw new JsonException("settings.json is empty");

            if (settings.Version > AppSettings.CurrentVersion)
            {
                unreadable = true;
                incompatible = true;
                AppLog.Warn(
                    $"Settings version {settings.Version} is newer than supported version {AppSettings.CurrentVersion}; " +
                    "the file will be left untouched");
                return new AppSettings();
            }

            if (settings.Version < AppSettings.CurrentVersion)
                throw new JsonException($"Unsupported settings version {settings.Version}");

            settings.Dock ??= new DockSettings();
            settings.Extensions ??= [];
            settings.Removed ??= [];
            settings.Removed.RemoveAll(e => e is null || string.IsNullOrWhiteSpace(e.Id));
            RemoveInvalidExtensionEntries(settings);
            return settings;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Файл занят (антивирус, синхронизация) или недоступен: это не значит, что он битый
            unreadable = true;
            AppLog.Error("Settings read failed; defaults are used, the file is left untouched", ex);
            return new AppSettings();
        }
        catch (Exception ex)
        {
            AppLog.Error("Settings load failed", ex);

            try
            {
                File.Move(FilePath, FilePath + ".bak", overwrite: true);
                AppLog.Warn("Broken settings.json moved to settings.json.bak; defaults are used");
            }
            catch (Exception moveEx)
            {
                unreadable = true;
                AppLog.Warn("Couldn't move broken settings.json to .bak; the file will be left untouched", moveEx);
            }

            return new AppSettings();
        }
    }

    private static void RemoveInvalidExtensionEntries(AppSettings settings)
    {
        var ids = new HashSet<string>(StringComparer.Ordinal);
        var valid = new List<ExtensionSettings>(settings.Extensions.Count);
        int removed = 0;

        foreach (var entry in settings.Extensions)
        {
            if (entry is null || string.IsNullOrWhiteSpace(entry.Id) || !ids.Add(entry.Id))
            {
                removed++;
                continue;
            }

            valid.Add(entry);
        }

        if (removed == 0)
            return;

        settings.Extensions = valid;
        AppLog.Warn($"Removed {removed} invalid or duplicate extension settings entr{(removed == 1 ? "y" : "ies")}");
    }

    private void Save()
    {
        if (!_canSave)
        {
            SaveFailed?.Invoke(new InvalidOperationException(
                $"Settings were created by a newer app version and cannot be saved by this version. " +
                $"Supported settings version: {AppSettings.CurrentVersion}."));
            return;
        }

        try
        {
            Directory.CreateDirectory(Dir);

            // Пишем во временный файл и подменяем: обрыв посреди записи не портит рабочий
            string tmp = FilePath + ".tmp";
            Current.Version = AppSettings.CurrentVersion;
            File.WriteAllText(tmp, JsonSerializer.Serialize(Current, SettingsJsonContext.Default.AppSettings));
            File.Move(tmp, FilePath, overwrite: true);
        }
        catch (Exception ex)
        {
            AppLog.Error("Settings save failed", ex, throttleKey: "settings-save");
            SaveFailed?.Invoke(ex);
        }
    }
}
