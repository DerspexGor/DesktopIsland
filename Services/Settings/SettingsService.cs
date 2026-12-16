using System.Text.Json;

namespace DesktopIsland.Services;

/// <summary>settings.json в LocalAppData. Любое изменение сохраняется сразу и поднимает Changed. UI-поток.</summary>
public sealed class SettingsService
{
    private static readonly string Dir = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DesktopIsland");
    private static readonly string FilePath = Path.Combine(Dir, "settings.json");

    public AppSettings Current { get; }

    public event Action? Changed;

    /// <summary>Не удалось записать файл: UI показывает ошибку, настройки в памяти остаются.</summary>
    public event Action<Exception>? SaveFailed;

    public SettingsService(IEnumerable<string> extensionIds)
    {
        Current = Load();

        // Новые расширения дописываются в конец с настройками по умолчанию.
        // Неизвестные Id не удаляем: например, Playground есть только в DEBUG, а порядок терять не надо.
        foreach (string id in extensionIds)
        {
            if (!Current.Extensions.Any(e => e.Id == id))
                Current.Extensions.Add(new ExtensionSettings { Id = id });
        }

        Save();
    }

    public ExtensionSettings For(string extensionId) =>
        Current.Extensions.First(e => e.Id == extensionId);

    public void Update(Action<AppSettings> change)
    {
        change(Current);
        Save();
        Changed?.Invoke();
    }

    private static AppSettings Load()
    {
        try
        {
            if (!File.Exists(FilePath))
                return new AppSettings();

            var settings = JsonSerializer.Deserialize(
                File.ReadAllText(FilePath),
                SettingsJsonContext.Default.AppSettings
            ) ?? throw new JsonException("settings.json is empty");

            settings.Dock ??= new DockSettings();
            settings.Extensions ??= [];
            return settings;
        }
        catch (Exception ex)
        {
            Log.Error("Settings load failed", ex);

            try
            {
                File.Move(FilePath, FilePath + ".bak", overwrite: true);
                Log.Warn("Broken settings.json moved to settings.json.bak; defaults are used");
            }
            catch (Exception moveEx)
            {
                Log.Warn("Couldn't move broken settings.json to .bak", moveEx);
            }

            return new AppSettings();
        }
    }

    private void Save()
    {
        try
        {
            Directory.CreateDirectory(Dir);

            // Пишем во временный файл и подменяем: обрыв посреди записи не портит рабочий
            string tmp = FilePath + ".tmp";
            File.WriteAllText(tmp, JsonSerializer.Serialize(Current, SettingsJsonContext.Default.AppSettings));
            File.Move(tmp, FilePath, overwrite: true);
        }
        catch (Exception ex)
        {
            Log.Error("Settings save failed", ex, throttleKey: "settings-save");
            SaveFailed?.Invoke(ex);
        }
    }
}
