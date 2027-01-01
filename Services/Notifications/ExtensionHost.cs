using DesktopIsland.Extensions;
using Microsoft.UI.Dispatching;
using System.Diagnostics;

namespace DesktopIsland.Services;

/// <summary>
/// Контракт расширения с Dock. Политика отправителя здесь (потолок приоритета, префикс Key,
/// отсечка при открытом Expand, снятие Persistent при открытии Expand), общий арбитраж в NotificationHub.
/// Любой поток: вызовы переносятся на UI-поток.
/// Граница с расширением: данные расширения проверяются здесь (Key, Duration, MaxPriority), а его колбэки
/// (OnClick) вызываются под защитой. Ошибки самого приложения (хаб, окна) не маскируются под сбой расширения.
/// </summary>
public sealed partial class ExtensionHost : IExtensionHost, INotificationSink, IDisposable
{
    private readonly IExtension _extension;
    private readonly NotificationHub _hub;
    private readonly WindowManager _windows;
    private readonly SettingsService _settings;
    private readonly AmbientService _ambient;
    private readonly DispatcherQueue _ui = DispatcherQueue.GetForCurrentThread();   // хост создаётся на UI-потоке
    private bool _wasShowing;
    private bool _enabled;
    private bool _signals;
    private bool _disposed;

    public ExtensionHost(
        IExtension extension,
        NotificationHub hub,
        WindowManager windows,
        SettingsService settings,
        AmbientService ambient)
    {
        _extension = extension;
        Log = AppLog.For(extension.Id);
        _hub = hub;
        _windows = windows;
        _settings = settings;
        _ambient = ambient;

        var s = settings.For(extension.Id);
        _enabled = s.Enabled;
        _signals = s.Signals;

        _windows.ExpandStateChanged += OnExpandStateChanged;
        _settings.Changed += OnSettingsChanged;
    }

    public ILogger Log { get; }

    public INotificationSink Notifications => this;

    public string DataDirectory =>
        Directory.CreateDirectory(Path.Combine(AppPaths.DataRoot, _extension.Id)).FullName;

    public bool IsEnabled => _enabled;
    public event Action<bool>? EnabledChanged;

    private bool SignalsAllowed => _enabled && _signals;
    public bool IsExpandShowing => _enabled && _windows.IsExpandShowing(_extension.Id);
    public bool IsAmbientActive => _enabled && ReferenceEquals(_ambient.Current, _extension);

    public event Action<bool>? ExpandShowingChanged;

    public void OpenExpand(string? extensionId = null) =>
        _windows.ShowExpand(extensionId ?? _extension.Id);

    void INotificationSink.Post(DockNotification n)
    {
        // Ошибка вызывающего: бросаем сразу и одинаково из любого потока
        ArgumentNullException.ThrowIfNull(n);
        ArgumentException.ThrowIfNullOrEmpty(n.Key);

        RunOnUi(() => PostCore(n));
    }

    void INotificationSink.Withdraw(string key)
    {
        ArgumentException.ThrowIfNullOrEmpty(key);
        RunOnUi(() => _hub.Withdraw(Prefix(key)));
    }

    void INotificationSink.WithdrawAll() => RunOnUi(() => _hub.WithdrawPrefix(KeyPrefix));

    /// <summary>Отписка от событий приложения. Идемпотентна. После вызова хост сигналов не принимает.</summary>
    public void Dispose()
    {
        if (_disposed)
            return;

        _disposed = true;
        _enabled = false;
        _windows.ExpandStateChanged -= OnExpandStateChanged;
        _settings.Changed -= OnSettingsChanged;
    }

    /// <summary>Расширение признано упавшим: сигналы больше не принимаем, уже показанные снимаем.</summary>
    public void Quarantine()
    {
        Dispose();
        _hub.WithdrawPrefix(KeyPrefix);
    }

    private void PostCore(DockNotification n)
    {
        if (_disposed || !SignalsAllowed)
            return;

        // Пока открыт Expand расширения, его данные пользователь и так видит: сигналы (любые) не показываем
        if (IsExpandShowing)
            return;

        var priority = (NotificationPriority)Math.Clamp((int)n.Priority, 0, (int)ReadMaxPriority());

        // Нулевая или отрицательная длительность: хаб использует значение по умолчанию
        TimeSpan? duration = n.Duration is { } d && d > TimeSpan.Zero ? d : null;

        // Свой OnClick расширения вызывается под защитой, действие по умолчанию это код приложения
        Action onClick = n.OnClick is { } custom
            ? () => RunCallback(custom, "OnClick")
            : () => OpenExpand();

#if DEBUG
        if (priority != n.Priority)
            Debug.WriteLine($"[Signals] {_extension.Id}: priority {n.Priority} -> {priority} (MaxPriority)");

        if (n.Mode == NotificationMode.Persistent && priority < NotificationPriority.High)
            Debug.WriteLine($"[Signals] {_extension.Id}: Persistent '{n.Key}' with {priority} becomes Transient");
#endif

        _hub.Post(n with
        {
            Key = Prefix(n.Key),
            Priority = priority,
            Duration = duration,
            OnClick = onClick
        });
    }

    private NotificationPriority ReadMaxPriority()
    {
        try
        {
            return _extension.MaxPriority;
        }
        catch (Exception ex)
        {
            App.Instance.ReportError(_extension, "MaxPriority", ex);
            return NotificationPriority.Normal;
        }
    }

    private void RunCallback(Action callback, string where)
    {
        try
        {
            callback();
        }
        catch (Exception ex)
        {
            App.Instance.ReportError(_extension, where, ex);
        }
    }

    private void RaiseSafe(Action raise, string where)
    {
        try { raise(); }
        catch (Exception ex) { App.Instance.MarkFailed(_extension, where, ex); }
    }

    private void OnExpandStateChanged()
    {
        bool showing = IsExpandShowing;

        if (showing == _wasShowing)
            return;

        _wasShowing = showing;

        // Открытие Expand = пользователь увидел данные: Persistent расширения снимаются
        if (showing)
            _hub.WithdrawPrefix(KeyPrefix, persistentOnly: true);

        RaiseSafe(() => ExpandShowingChanged?.Invoke(showing), "ExpandShowingChanged");
    }

    private void OnSettingsChanged()
    {
        var s = _settings.For(_extension.Id);

        bool enabledChanged = s.Enabled != _enabled;
        bool wasAllowed = SignalsAllowed;

        _enabled = s.Enabled;
        _signals = s.Signals;

        // Сигналы выключили (или само расширение): всё, что оно успело показать, снимаем
        if (wasAllowed && !SignalsAllowed)
            _hub.WithdrawPrefix(KeyPrefix);

        if (enabledChanged)
        {
            Log.Info(_enabled ? "Enabled" : "Disabled");
            RaiseSafe(() => EnabledChanged?.Invoke(_enabled), "EnabledChanged");
        }
    }

    private void RunOnUi(Action action)
    {
        if (_ui.HasThreadAccess)
            action();
        else
            _ui.TryEnqueue(() => action());
    }

    private string KeyPrefix => $"{_extension.Id}:";

    private string Prefix(string key) => KeyPrefix + key;
}
