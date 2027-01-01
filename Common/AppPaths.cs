using Windows.Storage;

namespace DesktopIsland.Common;

/// <summary>Физические пути. В MSIX LocalAppData виртуализуется: внешний процесс (Notepad, Explorer) видит файл только по реальному пути.</summary>
public static class AppPaths
{
    private static readonly string LocalRoot = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DesktopIsland");

    /// <summary>settings.json. Путь не менялся: в MSIX он виртуализуется, и переезд потерял бы настройки установленной версии.</summary>
    public static string SettingsDirectory { get; } = LocalRoot;

    /// <summary>Данные расширений: data\{id}. Удаляется только при полном удалении расширения.</summary>
    public static string DataRoot { get; } = Path.Combine(LocalRoot, "data");

    /// <summary>Packaged: LocalState пакета. Unpackaged: %LOCALAPPDATA%\DesktopIsland\logs.</summary>
    public static string LogDirectory { get; } = ResolveLogDirectory();

    private static string ResolveLogDirectory()
    {
        string root = LocalRoot;

        if (AppInfo.IsPackaged)
        {
            try
            {
                root = ApplicationData.Current.LocalFolder.Path;
            }
            catch { }   // запасной путь выше: логгер не должен падать
        }

        return Path.Combine(root, "logs");
    }
}
