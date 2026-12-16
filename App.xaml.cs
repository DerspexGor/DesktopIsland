using DesktopIsland.Extensions;
using DesktopIsland.Services;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;

namespace DesktopIsland;

public partial class App : Application
{
    private DispatcherQueue _ui = null!;
    private readonly HashSet<IExtension> _failed = [];

    private readonly Dictionary<IExtension, ILogger> _logs = [];

    /// <summary>Логгер расширения, выданный его хостом. null, пока хост не создан.</summary>
    public ILogger? LogOf(IExtension extension) => _logs.GetValueOrDefault(extension);

    public static App Instance { get; private set; } = null!;
    public StartupService Startup { get; } = new();
    public List<IExtension> Extensions { get; } = ExtensionRegistry.GetAll();
    public SettingsService Settings { get; private set; } = null!;
    public AmbientService Ambient { get; private set; } = null!;
    public NotificationHub Notifications { get; private set; } = null!;
    public WindowManager WindowManager { get; private set; } = null!;
    public TrayIconService TrayIcon { get; private set; } = null!;
    public bool IsFailed(IExtension extension) => _failed.Contains(extension);

    public IExtension? AmbientExtension => Ambient.Current;     // заменяет прежнее свойство

    /// <summary>Включённые расширения в порядке пользователя (порядок записей в settings.json).</summary>
    public IReadOnlyList<IExtension> ActiveExtensions =>
        (IExtension[])
        [
            .. Extensions
            .Where(e => !_failed.Contains(e) && Settings.For(e.Id).Enabled)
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
        Log.SessionStart(GetVersion(), Startup.IsSupported);   // IsSupported = есть package identity
        _ui = DispatcherQueue.GetForCurrentThread();
        Settings = new SettingsService(Extensions.Select(e => e.Id));   // до хаба и расширений
        Ambient = new AmbientService(Extensions, Settings, () => ActiveExtensions);   // до расширений: ловит их события
        Notifications = new NotificationHub();   // на UI-потоке
        WindowManager = new WindowManager();

        foreach (var extension in Extensions)
        {
            try
            {
                var host = new ExtensionHost(extension, Notifications, WindowManager, Settings, Ambient);
                _logs[extension] = host.Log;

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

    /// <summary>Расширение сломалось: пишем в лог и исключаем из Dock / Expand до перезапуска.</summary>
    public void MarkFailed(IExtension extension, string where, Exception ex)
    {
        var log = LogOf(extension);

        if (_failed.Add(extension))
        {
            if (log is null)
            {
                // Хоста ещё нет, логгера расширения тоже: полный стек идёт в общий лог
                Log.Error($"Extension '{extension.Id}' failed in {where}; excluded until restart", ex);
            }
            else
            {
                log.Error($"Failed in {where}; excluded until restart", ex);
                Log.Error($"Extension '{extension.Id}' failed in {where}; excluded until restart. Details are in the extension log.");
            }

            Ambient?.Refresh();
        }
        else if (log is not null)
        {
            log.Warn(
                $"Failed again in {where}: {ex.GetType().Name}: {ex.Message}",
                throttleKey: $"failed-again:{where}");
        }
        else
        {
            Log.Warn(
                $"Extension '{extension.Id}' failed again in {where}: {ex.GetType().Name}: {ex.Message}",
                throttleKey: $"failed-again:{extension.Id}:{where}");
        }
    }

    public void Shutdown() =>
        _ui.TryEnqueue(DispatcherQueuePriority.Low, ShutdownCore);

    private void RegisterCrashLogging()
    {
        // Только лог, e.Handled не трогаем: сбои не скрываем
        UnhandledException += (_, e) => Log.Error($"Unhandled UI exception: {e.Message}", e.Exception);

        AppDomain.CurrentDomain.UnhandledException += (_, e) =>
        {
            var ex = e.ExceptionObject as Exception;
            Log.Error(
                $"Fatal unhandled exception (terminating: {e.IsTerminating})" + (ex is null ? $": {e.ExceptionObject}" : ""),
                ex);
        };

        TaskScheduler.UnobservedTaskException += (_, e) =>
        {
            Log.Error("Unobserved task exception", e.Exception);
            e.SetObserved();
        };
    }

    private void ShutdownCore()
    {
        Log.Info("DesktopIsland exiting");

        foreach (var extension in Extensions)
            Guard($"Extension '{extension.Id}' Dispose", () => (extension as IDisposable)?.Dispose());

        Guard("Ambient Dispose", () => Ambient?.Dispose());
        Guard("TrayIcon Dispose", () => TrayIcon?.Dispose());
        Exit();
    }

    private static string GetVersion()
    {
        try
        {
            var v = Windows.ApplicationModel.Package.Current.Id.Version;
            return $"{v.Major}.{v.Minor}.{v.Build}.{v.Revision}";
        }
        catch
        {
            return typeof(App).Assembly.GetName().Version?.ToString() ?? "?";
        }
    }

    private static void Guard(string what, Action action)
    {
        try { action(); }
        catch (Exception ex) { Log.Error($"{what} failed", ex); }
    }
}
