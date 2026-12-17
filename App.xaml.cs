using DesktopIsland.Extensions;
using DesktopIsland.Services;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;

namespace DesktopIsland;

public partial class App : Application
{
    private DispatcherQueue _ui = null!;
    private readonly HashSet<IExtension> _failed = [];
    private readonly Dictionary<IExtension, ExtensionHost> _hosts = [];

    public static App Instance { get; private set; } = null!;
    public StartupService Startup { get; } = new();

    /// <summary>Все созданные расширения (включая отключённые и упавшие). Заполняется в OnLaunched.</summary>
    public IReadOnlyList<IExtension> Extensions { get; private set; } = [];

    public SettingsService Settings { get; private set; } = null!;
    public AmbientService Ambient { get; private set; } = null!;
    public NotificationHub Notifications { get; private set; } = null!;
    public WindowManager WindowManager { get; private set; } = null!;
    public TrayIconService TrayIcon { get; private set; } = null!;

    /// <summary>Набор упавших расширений изменился: Expand и Settings обновляют свои списки.</summary>
    public event Action? FailedChanged;

    public bool IsFailed(IExtension extension) => _failed.Contains(extension);

    public IExtension? AmbientExtension => Ambient.Current;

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
        AppLog.SessionStart();
        _ui = DispatcherQueue.GetForCurrentThread();

        // Конструкторы расширений уже под защитой обработчиков сбоев и защитой реестра
        Extensions = ExtensionRegistry.GetAll();

        Settings = new SettingsService(Extensions.Select(e => e.Id));   // до хаба и расширений
        Ambient = new AmbientService(Extensions, Settings, () => ActiveExtensions);   // до расширений: ловит их события
        Notifications = new NotificationHub();   // на UI-потоке
        WindowManager = new WindowManager();

        foreach (var extension in Extensions)
        {
            // Признано упавшим ещё до хоста (например, HasAmbient бросил в AmbientService)
            if (_failed.Contains(extension))
                continue;

            try
            {
                var host = new ExtensionHost(extension, Notifications, WindowManager, Settings, Ambient);
                _hosts[extension] = host;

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

    /// <summary>
    /// Ошибка расширения, после которой оно продолжает работать (заглушка вместо вида, сбой колбэка).
    /// Полный стек в ext-{id}.log, в общий лог короткая запись со ссылкой на него.
    /// </summary>
    public void ReportError(IExtension extension, string where, Exception ex)
    {
        string id = extension.Id;

        if (_hosts.TryGetValue(extension, out var host))
        {
            host.Log.Error($"Failed in {where}", ex, throttleKey: where);
            AppLog.Warn(
                $"Extension '{id}' failed in {where}. Details are in ext-{id}.log.",
                throttleKey: $"ext-error:{id}:{where}");
        }
        else
        {
            // Хоста ещё нет, логгера расширения тоже: полный стек идёт в общий лог
            AppLog.Error($"Extension '{id}' failed in {where}", ex, throttleKey: $"ext-error:{id}:{where}");
        }
    }

    /// <summary>
    /// Расширение сломалось: пишем в лог и исключаем до перезапуска. Карантин: хост перестаёт принимать
    /// сигналы и события, само расширение освобождается (контроллеры при этом останавливают опросы и таймеры).
    /// </summary>
    public void MarkFailed(IExtension extension, string where, Exception ex)
    {
        string id = extension.Id;
        _hosts.TryGetValue(extension, out var host);

        if (!_failed.Add(extension))
        {
            // Повторный сбой уже исключённого: стек уже в логе
            string message = $"Failed again in {where}: {ex.GetType().Name}: {ex.Message}";

            if (host is not null)
                host.Log.Warn(message, throttleKey: $"failed-again:{where}");
            else
                AppLog.Warn($"Extension '{id}': {message}", throttleKey: $"failed-again:{id}:{where}");

            return;
        }

        if (host is not null)
        {
            host.Log.Error($"Failed in {where}; excluded until restart", ex);
            AppLog.Error($"Extension '{id}' failed in {where}; excluded until restart. Details are in ext-{id}.log.");
        }
        else
        {
            AppLog.Error($"Extension '{id}' failed in {where}; excluded until restart", ex);
        }

        // Освобождаем после выхода из текущего стека: сбой мог произойти внутри самого расширения
        _ui.TryEnqueue(() => Quarantine(extension));

        FailedChanged?.Invoke();
        Ambient?.Refresh();
    }

    private void Quarantine(IExtension extension)
    {
        string id = extension.Id;

        Guard($"Extension '{id}' Dispose", () => (extension as IDisposable)?.Dispose());

        if (_hosts.TryGetValue(extension, out var host))
            Guard($"Extension '{id}' host quarantine", host.Quarantine);
    }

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

        // Упавшие расширения уже освобождены в Quarantine
        foreach (var extension in Extensions.Where(e => !_failed.Contains(e)))
            Guard($"Extension '{extension.Id}' Dispose", () => (extension as IDisposable)?.Dispose());

        foreach (var (extension, host) in _hosts)
            Guard($"Extension '{extension.Id}' host Dispose", host.Dispose);

        Guard("Ambient Dispose", () => Ambient?.Dispose());
        Guard("TrayIcon Dispose", () => TrayIcon?.Dispose());
        Exit();
    }

    private static void Guard(string what, Action action)
    {
        try { action(); }
        catch (Exception ex) { AppLog.Error($"{what} failed", ex); }
    }
}
