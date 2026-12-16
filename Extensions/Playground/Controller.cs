using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;

namespace DesktopIsland.Extensions.Playground;

/// <summary>Отправка сигналов через ExtensionHost: проверяется реальный путь (клэмп приоритета, префикс Key, OnClick).</summary>
public sealed class Controller
{
    private const string Glyph = "\uEBE8";

    private INotificationSink? _sink;
    private readonly HashSet<string> _keys = [];
    private bool _failNextExpandView;
    private bool _failNextDockView;

    public bool AmbientOn { get; private set; }
    public event Action? AmbientChanged;
    public void ArmExpandViewFault() => _failNextExpandView = true;
    public bool TakeExpandViewFault()
    {
        bool armed = _failNextExpandView;
        _failNextExpandView = false;
        return armed;
    }

    public bool TakeDockViewFault()
    {
        bool armed = _failNextDockView;
        _failNextDockView = false;
        return armed;
    }

    /// <summary>Playground становится Ambient, его CreateDockView бросит исключение.</summary>
    public void StartFailingAmbient()
    {
        _failNextDockView = true;
        AmbientOn = true;
        AmbientChanged?.Invoke();
    }

    public void StopAmbient()
    {
        _failNextDockView = false;
        AmbientOn = false;
        AmbientChanged?.Invoke();
    }

    public void Attach(IExtensionHost host) => _sink = host.Notifications;

    /// <summary>Создаётся по требованию: BitmapImage можно делать только на UI-потоке после старта приложения.</summary>
    public static ImageSource CreateImage() =>
        new BitmapImage(new Uri("ms-appx:///Assets/Square44x44Logo.scale-200.png"));

    public async Task PostAsync(DockNotification notification, int delayMs)
    {
        if (delayMs > 0)
            await Task.Delay(delayMs);

        Post(notification);
    }

    public void Withdraw(string key)
    {
        _sink?.Withdraw(key);
        _keys.Remove(key);
    }

    public void WithdrawAll()
    {
        foreach (string key in _keys.ToList())
            Withdraw(key);
    }

    private void Post(DockNotification n)
    {
        _keys.Add(n.Key);
        _sink?.Post(n);
    }

    private static DockNotification N(
        string key,
        string title,
        NotificationPriority priority,
        NotificationMode mode = NotificationMode.Transient,
        double? seconds = 5,
        double? progress = null,
        string subtitle = "Playground preset") =>
        new(key, title, subtitle, Glyph, priority, mode,
            seconds is { } s ? TimeSpan.FromSeconds(s) : null, progress);

    /// <summary>Сценарии из карточки «Signals: ручная проверка». Ожидаемый результат в комментарии к каждому.</summary>
    public async Task RunPresetAsync(string name, int delayMs)
    {
        // Проверка отсечки: Transient своего расширения не должен показываться при открытом Expand
        if (name == "hidden")
            delayMs = 0;

        if (delayMs > 0)
            await Task.Delay(delayMs);

        switch (name)
        {
            case "equal":
                // A остаётся, B ждёт в очереди и показывается после A
                Post(N("a", "A: Normal, first", NotificationPriority.Normal));
                Post(N("b", "B: Normal, waits", NotificationPriority.Normal));
                break;

            case "preempt":
                // B (High) вытесняет A, после B возвращается A
                Post(N("a", "A: Normal", NotificationPriority.Normal, seconds: 8));
                await Task.Delay(1000);
                Post(N("b", "B: High preempts A", NotificationPriority.High, seconds: 4));
                break;

            case "overflow":
                // Очередь 5: q1 показывается, q2 выбрасывается, остальные по порядку
                for (int i = 1; i <= 7; i++)
                    Post(N($"q{i}", $"Queue {i}", NotificationPriority.Normal, seconds: 3));
                break;

            case "low":
                // Low при занятом Dock отбрасывается
                Post(N("a", "A: Normal", NotificationPriority.Normal));
                Post(N("low", "Low: must not appear", NotificationPriority.Low, seconds: 3));
                break;

            case "persistent":
                // Висят до Withdraw, бейдж «+2»
                for (int i = 1; i <= 3; i++)
                    Post(N($"p{i}", $"Persistent High {i}", NotificationPriority.High, NotificationMode.Persistent, seconds: null));
                break;

            case "soft":
                // Persistent ниже High превращается в Transient ~10 с
                Post(N("soft", "Persistent Normal → Transient 10 s", NotificationPriority.Normal, NotificationMode.Persistent, seconds: null));
                break;

            case "progress":
                // Тот же Key заменяет сигнал без мерцания
                for (int i = 0; i <= 10; i++)
                {
                    Post(N("progress", "Progress", NotificationPriority.Normal, seconds: 2, progress: i / 10.0, subtitle: "Same Key replaces"));
                    await Task.Delay(400);
                }
                break;

            case "hidden":
                // Пока открыт Expand Playground, этот сигнал не должен появиться
                Post(N("hidden", "Must stay hidden", NotificationPriority.Normal));
                break;
        }
    }
}
