using Microsoft.UI.Xaml.Media.Imaging;
using Windows.Media.Control;
using Windows.Storage.Streams;

namespace DesktopIsland.Extensions.Music;

/// <summary>
/// Одна медиасессия: подписки, метаданные, позиция. События приходят на UI-потоке.
/// После Dispose ничего не сообщает.
/// </summary>
public sealed partial class MediaSessionItem : ObservableBase, IDisposable
{
    private readonly Action<Action> _post;      // перенос колбэков WinRT на UI-поток
    private readonly ILogger _log;
    private int _version;                       // отличает устаревшую загрузку метаданных
    private bool _disposed;
    private bool _primed;

    // Точка отсчёта: позиция в момент _anchorTime
    private TimeSpan _anchorPosition;
    private DateTimeOffset _anchorTime = DateTimeOffset.UtcNow;
    private double _playbackRate = 1.0;

    internal MediaSessionItem(
        GlobalSystemMediaTransportControlsSession source, Action<Action> post, ILogger log)
    {
        Source = source;
        _post = post;
        _log = log;

        Source.MediaPropertiesChanged += OnMediaPropertiesChanged;
        Source.PlaybackInfoChanged += OnPlaybackInfoChanged;
        Source.TimelinePropertiesChanged += OnTimelinePropertiesChanged;

        Id = source.SourceAppUserModelId;
        SourceName = ResolveSourceName(Id);

        MetadataChanged += () =>
        {
            OnPropertyChanged(nameof(Subtitle));
            OnPropertyChanged(nameof(Cover));
        };
        _ = LoadAppIconAsync();
        PlaybackChanged += () => OnPropertyChanged(nameof(StateGlyph));
    }

    public bool CanSeek { get; private set; }
    public TimeSpan StartTime { get; private set; }

    /// <summary>Позиция после перемотки, пока плеер не прислал свою.</summary>
    public void SetPosition(TimeSpan position)
    {
        _anchorPosition = position;
        _anchorTime = DateTimeOffset.UtcNow;
    }

    private bool _isActive;
    public bool IsActive { get => _isActive; set => SetProperty(ref _isActive, value); }

    public string Subtitle => Artist.Length > 0 ? $"{Title} · {Artist}" : Title;
    public string StateGlyph => IsPlaying ? Glyphs.Play : Glyphs.Pause;

    public GlobalSystemMediaTransportControlsSession Source { get; }
    public string Id { get; }

    /// <summary>Подпись источника для UI.</summary>
    public string SourceName { get; }

    private static string ResolveSourceName(string id)
    {
        // Packaged-приложения: имя из системы (Windows 10 2004+)
        if (OperatingSystem.IsWindowsVersionAtLeast(10, 0, 19041))
        {
            try
            {
                string name = Windows.ApplicationModel.AppInfo.GetFromAppUserModelId(id).DisplayInfo.DisplayName;
                if (!string.IsNullOrWhiteSpace(name))
                    return name;
            }
            catch { }   // Win32 или неизвестный Id
        }

        return id.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? id[..^4] : id;
    }

    /// <summary>Воспроизведение началось уже после первого чтения.</summary>
    public event Action? Started;

    public string Title { get; private set; } = "Unknown title";
    public string Artist { get; private set; } = "";
    public bool HasTitle { get; private set; }
    public BitmapImage? Cover { get; private set; }

    /// <summary>Значок приложения. null: система его не отдаёт (часто у Win32).</summary>
    public BitmapImage? AppIcon { get; private set; }

    private async Task LoadAppIconAsync()
    {
        if (!OperatingSystem.IsWindowsVersionAtLeast(10, 0, 19041))
            return;

        try
        {
            var logo = Windows.ApplicationModel.AppInfo.GetFromAppUserModelId(Id)
                .DisplayInfo.GetLogo(new Windows.Foundation.Size(32, 32));

            using var stream = await logo.OpenReadAsync();
            var bitmap = new BitmapImage();
            await bitmap.SetSourceAsync(stream);

            if (_disposed)
                return;

            AppIcon = bitmap;
            OnPropertyChanged(nameof(AppIcon));
        }
        catch { }   // неизвестный Id: останется общий значок
    }
    public TimeSpan Duration { get; private set; }
    public bool IsPlaying { get; private set; }

    public event Action? MetadataChanged;
    public event Action? PlaybackChanged;
    public event Action? TimelineChanged;

    /// <summary>Обложка загружена или её нет: метаданные трека окончательные.</summary>
    public event Action? TrackReady;

    /// <summary>Текущая позиция, посчитанная от точки отсчёта.</summary>
    public TimeSpan GetPosition()
    {
        var position = _anchorPosition;

        if (IsPlaying)
            position += (DateTimeOffset.UtcNow - _anchorTime) * _playbackRate;

        if (position < TimeSpan.Zero)
            position = TimeSpan.Zero;

        if (Duration > TimeSpan.Zero && position > Duration)
            position = Duration;

        return position;
    }

    public void UpdatePlaybackInfo()
    {
        if (_disposed)
            return;

        var info = Source.GetPlaybackInfo();

        if (info is null)
            return;

        bool playing =
            info.PlaybackStatus ==
            GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing;

        bool started = _primed && playing && !IsPlaying;
        _primed = true;
        _playbackRate = info.PlaybackRate ?? 1.0;

        if (playing != IsPlaying)
        {
            // Фиксируем позицию на момент смены play/pause, чтобы не было скачка
            _anchorPosition = GetPosition();
            _anchorTime = DateTimeOffset.UtcNow;
            IsPlaying = playing;
        }

        CanSeek = info.Controls.IsPlaybackPositionEnabled;
        PlaybackChanged?.Invoke();

        if (started)
            Started?.Invoke();
    }

    public void UpdateTimeline()
    {
        if (_disposed)
            return;

        var timeline = Source.GetTimelineProperties();

        if (timeline is null)
            return;

        StartTime = timeline.StartTime;

        var duration = timeline.EndTime - timeline.StartTime;
        Duration = duration > TimeSpan.Zero ? duration : TimeSpan.Zero;

        // Позиция из системы относится к LastUpdatedTime, а не к "сейчас"
        var reportedAt = timeline.LastUpdatedTime;
        var now = DateTimeOffset.UtcNow;

        // Часть приложений не заполняет это поле или отдаёт время из будущего
        if (reportedAt.Year < 2000 || reportedAt > now)
            reportedAt = now;

        _anchorPosition = timeline.Position - timeline.StartTime;
        _anchorTime = reportedAt;

        TimelineChanged?.Invoke();
    }
    private async Task<GlobalSystemMediaTransportControlsSessionMediaProperties> ReadPropertiesAsync()
    {
        for (int attempt = 0; ; attempt++)
        {
            try
            {
                return await Source.TryGetMediaPropertiesAsync();
            }
            catch (System.Runtime.InteropServices.COMException) when (attempt < 3 && !_disposed)
            {
                await Task.Delay(500);
            }
        }
    }
    public async Task LoadMetadataAsync()
    {
        if (_disposed)
            return;

        int version = ++_version;
        bool Stale() => _disposed || version != _version;

        try
        {
            var properties = await ReadPropertiesAsync();
            if (Stale()) return;

            bool hasTitle = !string.IsNullOrWhiteSpace(properties.Title);
            string title = hasTitle ? properties.Title : "Unknown title";
            string artist = properties.Artist ?? "";

            if (title != Title || artist != Artist)
                Cover = null;

            Title = title;
            Artist = artist;
            HasTitle = hasTitle;
            MetadataChanged?.Invoke();

            for (int attempt = 0; ; attempt++)
            {
                if (properties.Thumbnail is not null)
                {
                    var bitmap = await LoadCoverAsync(properties.Thumbnail);
                    if (Stale()) return;

                    Cover = bitmap;
                    MetadataChanged?.Invoke();
                    TrackReady?.Invoke();
                    return;
                }

                if (attempt >= 3)
                {
                    TrackReady?.Invoke();     // обложки нет
                    return;
                }

                await Task.Delay(500);
                if (Stale()) return;

                properties = await ReadPropertiesAsync();
                if (Stale()) return;
            }
        }
        catch (Exception ex)
        {
            _log.Warn("Music properties failed", ex, throttleKey: "music-props");
            if (Stale()) return;

            Cover = null;
            MetadataChanged?.Invoke();
            TrackReady?.Invoke();
        }
    }

    private static async Task<BitmapImage> LoadCoverAsync(IRandomAccessStreamReference thumbnail)
    {
        using var stream = await thumbnail.OpenReadAsync();

        // Только ширина: высота подстроится, пропорции обложки не искажаются
        var bitmap = new BitmapImage { DecodePixelWidth = 256 };

        await bitmap.SetSourceAsync(stream);
        return bitmap;
    }

    private void OnMediaPropertiesChanged(
        GlobalSystemMediaTransportControlsSession sender, MediaPropertiesChangedEventArgs args) =>
        _post(() => _ = LoadMetadataAsync());

    private void OnPlaybackInfoChanged(
        GlobalSystemMediaTransportControlsSession sender, PlaybackInfoChangedEventArgs args) =>
        _post(UpdatePlaybackInfo);

    private void OnTimelinePropertiesChanged(
        GlobalSystemMediaTransportControlsSession sender, TimelinePropertiesChangedEventArgs args) =>
        _post(UpdateTimeline);

    public void Dispose()
    {
        if (_disposed)
            return;

        _disposed = true;
        Source.MediaPropertiesChanged -= OnMediaPropertiesChanged;
        Source.PlaybackInfoChanged -= OnPlaybackInfoChanged;
        Source.TimelinePropertiesChanged -= OnTimelinePropertiesChanged;
    }
}
