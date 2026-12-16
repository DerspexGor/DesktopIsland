using DesktopIsland.Extensions;
using Microsoft.UI.Dispatching;
using System.Diagnostics;

namespace DesktopIsland.Services;

/// <summary>
/// Контракт расширения с Dock. Политика отправителя здесь (потолок приоритета, префикс Key,
/// отсечка при открытом Expand, снятие Persistent при открытии Expand), общий арбитраж в NotificationHub.
/// Любой поток: вызовы переносятся на UI-поток.
/// </summary>
public sealed partial class ExtensionHost : IExtensionHost, INotificationSink, IDisposable
{
    private readonly IExtension _extension;
    private readonly NotificationHub _hub;
    private readonly WindowManager _windows;
    private readonly DispatcherQueue _ui = DispatcherQueue.GetForCurrentThread();   // хост создаётся на UI-потоке
    private bool _wasShowing;
    private readonly SettingsService _settings;
    private readonly AmbientService _ambient;
    private bool _enabled;
    private bool _signals;
    private readonly ILogger _log;
    public ILogger Log => _log;

    public ExtensionHost(
        IExtension extension,
        NotificationHub hub,
        WindowManager windows,
        SettingsService settings,
        AmbientService ambient)
    {
        _extension = extension;
        _log = Common.Log.For(extension.Id);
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

    public INotificationSink Notifications => this;

    public bool IsEnabled => _enabled;
    public event Action<bool>? EnabledChanged;

    private bool SignalsAllowed => _enabled && _signals;
    public bool IsExpandShowing => _enabled && _windows.IsExpandShowing(_extension.Id);
    public bool IsAmbientActive => _enabled && ReferenceEquals(_ambient.Current, _extension);

    public event Action<bool>? ExpandShowingChanged;

    public void OpenExpand(string? extensionId = null) =>
        _windows.ShowExpand(extensionId ?? _extension.Id);

    void INotificationSink.Post(DockNotification n) => RunOnUi(() => PostCore(n));

    void INotificationSink.Withdraw(string key) => RunOnUi(() => _hub.Withdraw(Prefix(key)));

    void INotificationSink.WithdrawAll() => RunOnUi(() => _hub.WithdrawPrefix(KeyPrefix));

    public void Dispose()
    {
        _windows.ExpandStateChanged -= OnExpandStateChanged;
        _settings.Changed -= OnSettingsChanged;
    }

    private void PostCore(DockNotification n)
    {
        if (!SignalsAllowed)
            return;

        // Пока открыт Expand расширения, его данные пользователь и так видит: сигналы (любые) не показываем
        if (IsExpandShowing)
            return;

        var priority = (NotificationPriority)Math.Min((int)n.Priority, (int)_extension.MaxPriority);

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
            OnClick = n.OnClick ?? (() => OpenExpand())
        });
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
            _log.Info(_enabled ? "Enabled" : "Disabled");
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
