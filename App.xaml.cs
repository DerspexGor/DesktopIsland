using DesktopIsland.Extensions;
using DesktopIsland.Services;
using Microsoft.UI.Xaml;

namespace DesktopIsland;

public partial class App : Application
{
    public static App Instance { get; private set; } = null!;
    public WindowManager WindowManager { get; private set; } = null!;
    public TrayIconService TrayIcon { get; private set; } = null!;
    public List<IExtension> Extensions { get; } = ExtensionRegistry.GetAll();

    public App()
    {
        Instance = this;
        InitializeComponent();
    }

    protected override void OnLaunched(LaunchActivatedEventArgs args)
    {
        WindowManager = new WindowManager();
        WindowManager.Initialize();
        TrayIcon = new TrayIconService();
    }

    public void Shutdown()
    {
        foreach (var extension in Extensions)
            (extension as IDisposable)?.Dispose();

        TrayIcon?.Dispose();
        Exit();
    }
}
