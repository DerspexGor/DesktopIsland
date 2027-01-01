using DesktopIsland.Extensions;
using DesktopIsland.Services;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;

namespace DesktopIsland;

public partial class App : Application
{
    private const string OpenSettingsArg = "--settings";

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
        PluginXamlResources.Attach(this);   // до InitializeComponent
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

        // Выключенные расширения не загружаются, поэтому настройки читаются до создания.
        var applied = PluginStore.ApplyPending();     // до Scan и загрузки DLL

        var plugins = PluginStore.Scan().Where(p => p.Approved && p.Problem is null).ToList();
        Settings = new SettingsService(ExtensionRegistry.BuiltInIds.Concat(plugins.Select(p => p.Id)));

        foreach (var op in applied)
        {
            if (op.Kind == OperationKind.Uninstall)
                Settings.Forget(op.Id, keep: !op.DeleteData);

            Guard($"Finish {op.Kind} of '{op.Id}'", () => PluginStore.Finish(op));
        }

        // Конструкторы расширений уже под защитой обработчиков сбоев и защитой реестра
        Extensions = ExtensionRegistry.GetAll(plugins.Where(p => Settings.For(p.Id).Enabled));

        Runtime = new ExtensionRuntime();   // до Ambient: AmbientService может сообщить о сбое уже в конструкторе

        Ambient = new AmbientService(Extensions, Settings, Runtime, () => ActiveExtensions);   // до расширений: ловит их события
        Notifications = new NotificationHub();   // на UI-потоке
        WindowManager = new WindowManager();

        foreach (var extension in Extensions)
        {
            // Признано упавшим ещё до хоста (например, HasAmbient бросил в AmbientService)
            if (Runtime.IsFailed(extension))
                continue;

            Connect(extension);
        }

        TrayIcon = new TrayIconService();
        WindowManager.Initialize();

        if (Environment.GetCommandLineArgs().Contains(OpenSettingsArg))
            WindowManager.ShowSettings("extensions");
    }

    private void Connect(IExtension extension)
    {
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

    /// <summary>Подключает активированное внешнее расширение без перезапуска. UI-поток.</summary>
    public IExtension AddPlugin(PluginInfo plugin)
    {
        if (Extensions.Any(e => e.Id == plugin.Id))
            throw new InvalidOperationException($"Extension '{plugin.Id}' is already connected");

        var extension = PluginStore.Create(plugin);

        Settings.Ensure(extension.Id);      // до списка: ActiveExtensions читает настройки
        Extensions = (IExtension[])[.. Extensions, extension];
        Ambient.Add(extension);
        Connect(extension);
        return extension;
    }

    /// <summary>Отключает расширение. Его DLL остаётся в памяти до перезапуска. UI-поток.</summary>
    public void RemovePlugin(IExtension extension)
    {
        Extensions = (IExtension[])[.. Extensions.Where(e => e != extension)];
        Ambient.Remove(extension);

        if (!Runtime.IsFailed(extension))   // упавшее уже освобождено в Quarantine
        {
            Guard($"Extension '{extension.Id}' Dispose", () => (extension as IDisposable)?.Dispose());

            if (Runtime.Hosts.TryGetValue(extension, out var host))
                Guard($"Extension '{extension.Id}' host quarantine", host.Quarantine);
        }

        Runtime.RemoveHost(extension);
    }

    /// <summary>Ошибка расширения, после которой оно продолжает работать (заглушка вместо вида, сбой колбэка). Только лог.</summary>
    public void ReportError(IExtension extension, string where, Exception ex) =>
        Runtime.ReportError(extension, where, ex);

    /// <summary>Расширение сломалось: учёт, лог, карантин и уведомление подписчиков делает ExtensionRuntime.</summary>
    public void MarkFailed(IExtension extension, string where, Exception ex) =>
        Runtime.MarkFailed(extension, where, ex);

    public void Shutdown() =>
        _ui.TryEnqueue(DispatcherQueuePriority.Low, () => ShutdownCore(restart: false));

    /// <summary>Обычный выход и запуск заново: так освобождаются DLL расширений.</summary>
    public void Restart() =>
        _ui.TryEnqueue(DispatcherQueuePriority.Low, () => ShutdownCore(restart: true));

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

    private void ShutdownCore(bool restart)
    {
        AppLog.Info(restart ? "DesktopIsland restarting" : "DesktopIsland exiting");

        Guard("WindowManager Shutdown", () => WindowManager?.Shutdown());

        // Упавшие расширения уже освобождены в Quarantine
        foreach (var extension in Extensions.Where(e => !Runtime.IsFailed(e)))
            Guard($"Extension '{extension.Id}' Dispose", () => (extension as IDisposable)?.Dispose());

        foreach (var (extension, host) in Runtime.Hosts)
            Guard($"Extension '{extension.Id}' host Dispose", host.Dispose);

        Guard("Ambient Dispose", () => Ambient?.Dispose());
        Guard("TrayIcon Dispose", () => TrayIcon?.Dispose());

        if (restart)
        {
            // Иначе новый экземпляр увидит занятый мьютекс и сразу закроется
            Guard("Release single instance mutex", () =>
            {
                _instanceMutex?.ReleaseMutex();
                _instanceMutex?.Dispose();
            });

            // При успехе не возвращается
            var failure = Microsoft.Windows.AppLifecycle.AppInstance.Restart(OpenSettingsArg);
            AppLog.Error($"Restart failed: {failure}");
        }

        Exit();
    }

    internal static void Guard(string what, Action action)
    {
        try { action(); }
        catch (Exception ex) { AppLog.Error($"{what} failed", ex); }
    }
}
