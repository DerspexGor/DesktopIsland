using DesktopIsland.Extensions;
using DesktopIsland.Services;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;

namespace DesktopIsland;

public partial class App : Application
{
    private DispatcherQueue _ui = null!;
    public static App Instance { get; private set; } = null!;
    public StartupService Startup { get; } = new();
    public WindowManager WindowManager { get; private set; } = null!;
    public TrayIconService TrayIcon { get; private set; } = null!;
    public NotificationHub Notifications { get; private set; } = null!;
    public List<IExtension> Extensions { get; } = ExtensionRegistry.GetAll();
    public SettingsService Settings { get; private set; } = null!;
    public AmbientService Ambient { get; private set; } = null!;

    public IExtension? AmbientExtension => Ambient.Current;     // заменяет прежнее свойство

    /// <summary>Включённые расширения в порядке пользователя (порядок записей в settings.json).</summary>
    public IReadOnlyList<IExtension> ActiveExtensions =>
        (IExtension[])
        [
            .. Extensions
            .Where(e => Settings.For(e.Id).Enabled)
            .OrderBy(e => Settings.Current.Extensions.FindIndex(s => s.Id == e.Id))
        ];

    public App()
    {
        Instance = this;
        InitializeComponent();
    }

    protected override void OnLaunched(LaunchActivatedEventArgs args)
    {
        _ui = DispatcherQueue.GetForCurrentThread();
        Settings = new SettingsService(Extensions.Select(e => e.Id));   // до хаба и расширений
        Ambient = new AmbientService(Extensions, Settings, () => ActiveExtensions);   // до расширений: ловит их события
        Notifications = new NotificationHub();   // на UI-потоке
        WindowManager = new WindowManager();

        foreach (var extension in Extensions)
            extension.Initialize(new ExtensionHost(extension, Notifications, WindowManager, Settings, Ambient));

        WindowManager.Initialize();
        TrayIcon = new TrayIconService();
    }

    public void Shutdown() =>
        _ui.TryEnqueue(DispatcherQueuePriority.Low, ShutdownCore);

    private void ShutdownCore()
    {
        foreach (var extension in Extensions)
            (extension as IDisposable)?.Dispose();

        Ambient?.Dispose();
        TrayIcon?.Dispose();
        Exit();
    }
}
