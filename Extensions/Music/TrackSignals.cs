using Microsoft.UI.Xaml.Media;

namespace DesktopIsland.Extensions.Music;

/// <summary>
/// Сигнал о смене трека: дедуп по Title + Artist, без сигнала до первой загрузки.
/// Seen и Announce разделены намеренно: обложка грузится асинхронно, а флаг ожидания
/// переживает отменённые (Stale) обновления.
/// </summary>
internal sealed class TrackSignals(INotificationSink sink)
{
    private const string Key = "track";

    private string? _lastTrack;        // Title + Artist последнего известного трека
    private bool _baselineReady;       // true после первой загрузки: до неё сигналов нет
    private bool _announcePending;

    /// <summary>Первая загрузка завершена: дальше смена трека даёт сигнал.</summary>
    public void MarkBaselineReady() => _baselineReady = true;

    /// <summary>Трек увидели (обложка ещё не готова). Если он новый, сигнал ждёт Announce.</summary>
    public void Seen(string title, string artist)
    {
        string key = $"{title}\u0001{artist}";
        if (key == _lastTrack)
            return;

        _lastTrack = key;

        if (_baselineReady)
            _announcePending = true;
    }

    /// <summary>Обложка загружена или её нет: отправить сигнал, если он ожидает.</summary>
    public void Announce(string title, string artist, ImageSource? cover)
    {
        if (!_announcePending)
            return;

        _announcePending = false;

        sink.Post(new DockNotification(
            Key: Key,
            Title: title,
            Subtitle: artist.Length > 0 ? artist : null,
            Glyph: "\uE189",
            Priority: NotificationPriority.Normal,
            Mode: NotificationMode.Transient,
            Duration: TimeSpan.FromSeconds(4),
            Image: cover));
    }
}
