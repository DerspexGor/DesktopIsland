using Microsoft.Win32;
using Windows.ApplicationModel;

namespace DesktopIsland.Services;

/// <summary>
/// Автозапуск. MSIX: StartupTask из манифеста. Unpackaged: ключ Run в HKCU.
/// Состояние хранит Windows, не settings.json.
/// </summary>
public static class StartupService
{
    private const string TaskId = "DesktopIslandStartup";
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";

    // Сюда Windows пишет отключение из диспетчера задач и параметров
    private const string ApprovedKey =
        @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run";

    public static async Task<StartupTaskState> GetStateAsync() =>
        Common.AppInfo.IsPackaged
            ? (await StartupTask.GetAsync(TaskId)).State
            : GetRunState();

    public static async Task SetAsync(bool enable)
    {
        if (!Common.AppInfo.IsPackaged)
        {
            SetRun(enable);
            return;
        }

        var task = await StartupTask.GetAsync(TaskId);

        if (enable)
            await task.RequestEnableAsync();
        else
            task.Disable();
    }

    private static string Command => $"\"{Environment.ProcessPath}\"";

    private static StartupTaskState GetRunState()
    {
        using var run = Registry.CurrentUser.OpenSubKey(RunKey);

        // Запись от другой копии приложения (другой путь) считаем выключенной
        if (run?.GetValue(Common.AppInfo.Name) is not string command
            || !string.Equals(command, Command, StringComparison.OrdinalIgnoreCase))
        {
            return StartupTaskState.Disabled;
        }

        using var approved = Registry.CurrentUser.OpenSubKey(ApprovedKey);

        // Нечётный первый байт: отключено пользователем
        return approved?.GetValue(Common.AppInfo.Name) is byte[] { Length: > 0 } data && (data[0] & 1) != 0
            ? StartupTaskState.DisabledByUser
            : StartupTaskState.Enabled;
    }

    private static void SetRun(bool enable)
    {
        using var run = Registry.CurrentUser.CreateSubKey(RunKey);

        if (enable)
            run.SetValue(Common.AppInfo.Name, Command);
        else
            run.DeleteValue(Common.AppInfo.Name, throwOnMissingValue: false);
    }
}
