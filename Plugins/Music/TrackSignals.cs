using Microsoft.UI.Xaml.Media;

namespace DesktopIsland.Extensions.Music;

/// <summary>
/// Сигнал о смене трека: дедуп по Title + Artist, без сигнала до первой загрузки.
/// Пока Music выбранное Ambient, сигнала нет: трек уже виден в Dock.
/// После нового трека Announce шлёт сигнал ещё CoverWindow: обложка может прийти позже
/// заглушки (браузеры), повторный Post с тем же Key её заменяет.
/// </summary>
internal sealed class TrackSignals(IExtensionHost host)
{
    private const string Key = "track";
    private static readonly TimeSpan CoverWindow = TimeSpan.FromSeconds(3);

    private string? _lastTrack;                 // Title + Artist последнего известного трека
    private bool _baselineReady;                // true после первой загрузки: до неё сигналов нет
    private DateTimeOffset _announceUntil;      // до этого момента Announce отправляет сигнал
    private bool _silentNext;

    /// <summary>true: следующий увиденный трек запоминается без сигнала (плеер переключил пользователь).</summary>
    public void SilenceNext(bool silent)
    {
        _silentNext = silent;

        if (silent)
            _announceUntil = default;
    }

    /// <summary>Первая загрузка завершена: дальше смена трека даёт сигнал.</summary>
    public void MarkBaselineReady() => _baselineReady = true;

    /// <summary>Трек увидели (обложка ещё не готова). Если он новый, открывается окно для Announce.</summary>
    public void Seen(string title, string artist)
    {
        string key = $"{title}\u0001{artist}";
        bool isNewTrack = !string.Equals(_lastTrack, key, StringComparison.Ordinal);

        if (_silentNext)
        {
            _silentNext = false;
            _lastTrack = key;
            return;
        }

        if (!isNewTrack)
            return;

        _lastTrack = key;

        if (_baselineReady)
            _announceUntil = DateTimeOffset.UtcNow + CoverWindow;
    }

    /// <summary>Обложка загружена или её нет: отправить сигнал, пока окно открыто.</summary>
    public void Announce(string title, string artist, ImageSource? cover)
    {
        if (DateTimeOffset.UtcNow > _announceUntil)
            return;

        // Music сейчас в Dock: пользователь видит смену трека там. Сигнал был бы дублем.
        if (host.IsAmbientActive)
            return;

        host.Notifications.Post(new DockNotification(
            Key: Key,
            Title: title,
            Subtitle: artist.Length > 0 ? artist : null,
            Glyph: Glyphs.Music,
            Priority: NotificationPriority.Normal,
            Mode: NotificationMode.Transient,
            Duration: TimeSpan.FromSeconds(4),
            Image: cover));
    }
}
