using Windows.ApplicationModel;
using Windows.Storage;

namespace DesktopIsland.Common;

/// <summary>Физические пути. В MSIX LocalAppData виртуализуется: внешний процесс (Notepad, Explorer) видит файл только по реальному пути.</summary>
public static class AppPaths
{
    public static bool IsPackaged { get; } = DetectPackaged();

    /// <summary>Packaged: LocalState пакета. Unpackaged: %LOCALAPPDATA%\DesktopIsland\logs.</summary>
    public static string LogDirectory { get; } = ResolveLogDirectory();

    private static string ResolveLogDirectory()
    {
        string root = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DesktopIsland");

        if (IsPackaged)
        {
            try {
                root = ApplicationData.Current.LocalFolder.Path;
            }
            catch { }   // запасной путь выше: логгер не должен падать
        }

        return Path.Combine(root, "logs");
    }

    private static bool DetectPackaged()
    {
        try {
            _ = Package.Current.Id;
            return true;
        }
        catch {
            return false;
        }
    }
}
