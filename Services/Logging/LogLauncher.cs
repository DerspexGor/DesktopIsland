using System.Diagnostics;

namespace DesktopIsland.Services;

/// <summary>
/// Открытие файлов логов во внешних программах (Notepad, Проводник).
/// Исключения наружу не выпускает: false значит «не получилось», причина записана в общий лог.
/// </summary>
public static class LogLauncher
{
    /// <summary>Открывает файл в Notepad. false: файла нет или запуск не удался.</summary>
    public static bool Open(string path)
    {
        if (!File.Exists(path))
        {
            AppLog.Warn($"Log file doesn't exist yet: {Path.GetFileName(path)}", throttleKey: "open-log");
            return false;
        }

        return Start("notepad.exe", $"\"{path}\"");
    }

    /// <summary>Проводник с выделенным файлом, а если файла ещё нет, просто его папка. false: запуск не удался.</summary>
    public static bool ShowInFolder(string path)
    {
        string args = File.Exists(path)
            ? $"/select,\"{path}\""
            : $"\"{Path.GetDirectoryName(path) ?? AppLog.LogDirectory}\"";

        return Start("explorer.exe", args);
    }

    private static bool Start(string exe, string args)
    {
        try
        {
            Process.Start(new ProcessStartInfo(exe, args) { UseShellExecute = true })?.Dispose();
            return true;
        }
        catch (Exception ex)
        {
            AppLog.Warn($"Couldn't launch {exe} for the log", ex, throttleKey: "open-log");
            return false;
        }
    }
}
