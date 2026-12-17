using Windows.ApplicationModel;

namespace DesktopIsland.Common;

public static class AppInfo
{
    public const string Name = "DesktopIsland";
    public static readonly Uri RepositoryUri = new("https://github.com/DerspexGor/DesktopIsland");

    /// <summary>Есть package identity (MSIX). Unpackaged: StartupTask и ApplicationData недоступны.</summary>
    public static bool IsPackaged { get; } = DetectPackaged();

    /// <summary>MSIX: версия из манифеста. Unpackaged: из сборки.</summary>
    public static System.Version Version { get; } = ResolveVersion();

    private static bool DetectPackaged()
    {
        try
        {
            _ = Package.Current.Id;
            return true;
        }
        catch
        {
            return false;
        }
    }

    private static System.Version ResolveVersion()
    {
        if (IsPackaged)
        {
            try
            {
                var v = Package.Current.Id.Version;
                return new System.Version(v.Major, v.Minor, v.Build, v.Revision);
            }
            catch { }
        }

        return typeof(AppInfo).Assembly.GetName().Version ?? new System.Version();
    }
}
