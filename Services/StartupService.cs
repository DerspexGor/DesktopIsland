using Windows.ApplicationModel;

namespace DesktopIsland.Services;

/// <summary>Автозапуск через StartupTask из манифеста. Состояние хранит Windows, не settings.json.</summary>
public sealed class StartupService
{
    private const string TaskId = "DesktopIslandStartup";

    // В Unpackaged-профиле идентичности пакета нет, StartupTask недоступен
    public bool IsSupported { get; } = HasPackageIdentity();

    public async Task<StartupTaskState> GetStateAsync() =>
        IsSupported ? (await StartupTask.GetAsync(TaskId)).State : StartupTaskState.Disabled;

    public static async Task SetAsync(bool enable)
    {
        var task = await StartupTask.GetAsync(TaskId);

        if (enable)
            await task.RequestEnableAsync();
        else
            task.Disable();
    }

    private static bool HasPackageIdentity()
    {
        try { _ = Package.Current.Id; return true; }
        catch { return false; }
    }
}