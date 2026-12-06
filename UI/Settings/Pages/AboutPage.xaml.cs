using Microsoft.UI.Xaml.Controls;
using Windows.ApplicationModel;

namespace DesktopIsland.UI;

public sealed partial class AboutPage : UserControl
{
    public string Version { get; } = GetVersion();

    public AboutPage() => InitializeComponent();

    // MSIX: версия из манифеста. Unpackaged: из сборки.
    private static string GetVersion()
    {
        string version;

        try
        {
            var v = Package.Current.Id.Version;
            version = $"{v.Major}.{v.Minor}.{v.Build}";
        }
        catch
        {
            version = typeof(App).Assembly.GetName().Version?.ToString(3) ?? "?";
        }

        return $"Version {version}";
    }
}
