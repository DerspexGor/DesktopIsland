using DesktopIsland.Extensions;
using DesktopIsland.Services;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;

namespace DesktopIsland;

public partial class App : Application
{
    private DispatcherQueue _ui = null!;

    public static App Instance { get; private set; } = null!;
    private static Mutex? _instanceMutex;

    /// <summary>Все созданные расширения (включая отключённые и упавшие). Заполняется в OnLaunched.</summary>
    public IReadOnlyList<IExtension> Extensions { get; private set; } = [];

    public ExtensionRuntime Runtime { get; private set; } = null!;
    public SettingsService Settings { get; private set; } = null!;
    public AmbientService Ambient { get; private set; } = null!;
    public NotificationHub Notifications { get; private set; } = null!;
    public WindowManager WindowManager { get; private set; } = null!;
    public TrayIconService TrayIcon { get; private set; } = null!;

    /// <summary>Включённые расширения в порядке пользователя (порядок записей в settings.json).</summary>
    public IReadOnlyList<IExtension> ActiveExtensions =>
        (IExtension[])
        [
            .. Extensions
            .Where(e => !Runtime.IsFailed(e) && Settings.For(e.Id).Enabled)
            .OrderBy(e => Settings.Current.Extensions.FindIndex(s => s.Id == e.Id))
        ];

    public App()
    {
        Instance = this;
        InitializeComponent();
        RegisterCrashLogging();
    }

    protected override void OnLaunched(LaunchActivatedEventArgs args)
    {
        _instanceMutex = new Mutex(true, "DesktopIsland.SingleInstance", out bool isFirst);
        if (!isFirst)
        {
            Exit();
            return;
        }

        AppLog.SessionStart();
        _ui = DispatcherQueue.GetForCurrentThread();

        // Конструкторы расширений уже под защитой обработчиков сбоев и защитой реестра
        Extensions = ExtensionRegistry.GetAll();

        Runtime = new ExtensionRuntime();   // до Ambient: AmbientService может сообщить о сбое уже в конструкторе
        Settings = new SettingsService(Extensions.Select(e => e.Id));   // до хаба и расширений
        Ambient = new AmbientService(Extensions, Settings, Runtime, () => ActiveExtensions);   // до расширений: ловит их события
        Notifications = new NotificationHub();   // на UI-потоке
        WindowManager = new WindowManager();

        foreach (var extension in Extensions)
        {
            // Признано упавшим ещё до хоста (например, HasAmbient бросил в AmbientService)
            if (Runtime.IsFailed(extension))
                continue;

            try
            {
                var host = new ExtensionHost(extension, Notifications, WindowManager, Settings, Ambient);
                Runtime.AddHost(extension, host);

                extension.Initialize(host);
                host.Log.Info($"Initialized (enabled: {Settings.For(extension.Id).Enabled})");
            }
            catch (Exception ex)
            {
                MarkFailed(extension, "Initialize", ex);
            }
        }

        WindowManager.Initialize();
        TrayIcon = new TrayIconService();
    }

    /// <summary>Ошибка расширения, после которой оно продолжает работать (заглушка вместо вида, сбой колбэка). Только лог.</summary>
    public void ReportError(IExtension extension, string where, Exception ex) =>
        Runtime.ReportError(extension, where, ex);

    /// <summary>Расширение сломалось: учёт, лог, карантин и уведомление подписчиков делает ExtensionRuntime.</summary>
    public void MarkFailed(IExtension extension, string where, Exception ex) =>
        Runtime.MarkFailed(extension, where, ex);

    public void Shutdown() =>
        _ui.TryEnqueue(DispatcherQueuePriority.Low, ShutdownCore);

    private void RegisterCrashLogging()
    {
        // Только лог, e.Handled не трогаем: сбои не скрываем
        UnhandledException += (_, e) => AppLog.Error($"Unhandled UI exception: {e.Message}", e.Exception);

        AppDomain.CurrentDomain.UnhandledException += (_, e) =>
        {
            var ex = e.ExceptionObject as Exception;
            AppLog.Error(
                $"Fatal unhandled exception (terminating: {e.IsTerminating})" + (ex is null ? $": {e.ExceptionObject}" : ""),
                ex);
        };

        TaskScheduler.UnobservedTaskException += (_, e) =>
        {
            AppLog.Error("Unobserved task exception", e.Exception);
            e.SetObserved();
        };
    }

    private void ShutdownCore()
    {
        AppLog.Info("DesktopIsland exiting");

        Guard("WindowManager Shutdown", () => WindowManager?.Shutdown());

        // Упавшие расширения уже освобождены в Quarantine
        foreach (var extension in Extensions.Where(e => !Runtime.IsFailed(e)))
            Guard($"Extension '{extension.Id}' Dispose", () => (extension as IDisposable)?.Dispose());

        foreach (var (extension, host) in Runtime.Hosts)
            Guard($"Extension '{extension.Id}' host Dispose", host.Dispose);

        Guard("Ambient Dispose", () => Ambient?.Dispose());
        Guard("TrayIcon Dispose", () => TrayIcon?.Dispose());
        Exit();
    }

    internal static void Guard(string what, Action action)
    {
        try { action(); }
        catch (Exception ex) { AppLog.Error($"{what} failed", ex); }
    }
}
