using DesktopIsland.Extensions;
using DesktopIsland.Services;
using Microsoft.UI.Xaml;

namespace DesktopIsland;

public partial class App : Application
{
    public static App Instance { get; private set; } = null!;
    public WindowManager WindowManager { get; private set; } = null!;
    public TrayIconService TrayIcon { get; private set; } = null!;
    public NotificationHub Notifications { get; private set; } = null!;
    public List<IExtension> Extensions { get; } = ExtensionRegistry.GetAll();
    // Порядок в списке = порядок пользователя (позже из настроек)
    public IExtension? AmbientExtension => Extensions.FirstOrDefault(e => e.HasAmbient);


    public App()
    {
        Instance = this;
        InitializeComponent();
    }

    protected override void OnLaunched(LaunchActivatedEventArgs args)
    {
        Notifications = new NotificationHub();   // на UI-потоке
        WindowManager = new WindowManager();

        foreach (var extension in Extensions)
            extension.Initialize(new ExtensionHost(extension, Notifications, WindowManager));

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
