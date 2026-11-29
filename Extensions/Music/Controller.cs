using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using System.Diagnostics;
using Windows.Foundation;
using Windows.Media.Control;

namespace DesktopIsland.Extensions.Music;

public sealed partial class Controller : ObservableBase, IDisposable
{
    private readonly DispatcherQueue _dispatcherQueue;
    private readonly DispatcherQueueTimer? _positionTimer;
    private INotificationSink? _notifications;
    private string? _lastTrack;        // Title + Artist последнего известного трека
    private bool _baselineReady;       // true после первой загрузки: до неё сигналов нет
    private int _mediaVersion;
    private bool _announcePending;
    private bool _expandActive;        // Expand на экране: только тогда нужна позиция


    private GlobalSystemMediaTransportControlsSessionManager? _manager;
    private GlobalSystemMediaTransportControlsSession? _session;

    // Точка отсчёта: позиция в момент _anchorTime. Текущая позиция считается от неё.
    private TimeSpan _anchorPosition;
    private DateTimeOffset _anchorTime = DateTimeOffset.UtcNow;
    private double _playbackRate = 1.0;

    private string _title = "Nothing playing";
    private string _artist = "";
    private TimeSpan _position;
    private TimeSpan _duration;
    private bool _isPlaying;
    private bool _isAvailable;
    private BitmapImage? _cover;

    public string Title
    {
        get => _title;
        private set => SetProperty(ref _title, value);
    }

    public BitmapImage? Cover
    {
        get => _cover;
        private set => SetProperty(ref _cover, value);
    }

    public string Artist
    {
        get => _artist;
        private set => SetProperty(ref _artist, value);
    }

    public TimeSpan Position
    {
        get => _position;
        private set
        {
            if (!SetProperty(ref _position, value))
                return;

            OnPropertyChanged(nameof(PositionText));
            OnPropertyChanged(nameof(Progress));
        }
    }

    public TimeSpan Duration
    {
        get => _duration;
        private set
        {
            if (!SetProperty(ref _duration, value))
                return;

            OnPropertyChanged(nameof(DurationText));
            OnPropertyChanged(nameof(DurationSeconds));
            OnPropertyChanged(nameof(Progress));
        }
    }

    public bool IsPlaying
    {
        get => _isPlaying;
        private set
        {
            if (!SetProperty(ref _isPlaying, value))
                return;

            OnPropertyChanged(nameof(PlaybackGlyph));
            UpdatePositionTimer();
        }
    }

    public bool IsAvailable
    {
        get => _isAvailable;
        private set => SetProperty(ref _isAvailable, value);
    }

    public string PositionText => FormatTime(Position);

    public string DurationText => FormatTime(Duration);

    public double DurationSeconds => Math.Max(1, Duration.TotalSeconds);

    public double Progress => Math.Clamp(
        Position.TotalSeconds,
        0,
        Duration.TotalSeconds
    );

    public string PlaybackGlyph => IsPlaying ? "\uE769" : "\uE768";

    private static string FormatTime(TimeSpan time)
    {
        return time.TotalHours >= 1
            ? time.ToString(@"h\:mm\:ss")
            : time.ToString(@"m\:ss");
    }

    public Controller()
    {
        _dispatcherQueue = DispatcherQueue.GetForCurrentThread()
            ?? throw new InvalidOperationException(
                "Music.Controller must be created on the UI thread."
            );

        _positionTimer = _dispatcherQueue.CreateTimer();
        _positionTimer.Interval = TimeSpan.FromMilliseconds(100);
        _positionTimer.Tick += (_, _) => SyncPosition();
    }

    public void Start(IExtensionHost host)
    {
        _notifications = host.Notifications;
        _ = InitializeAsync();
    }

    private async Task InitializeAsync()
    {
        try
        {
            _manager =
                await GlobalSystemMediaTransportControlsSessionManager.RequestAsync();

            _manager.CurrentSessionChanged += OnCurrentSessionChanged;
            _manager.SessionsChanged += OnSessionsChanged;

            await RefreshSessionAsync();

            _baselineReady = true;
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"Music init failed: {ex}");
            IsAvailable = false;
            Title = "Music unavailable";
        }
    }

    /// <summary>Expand на экране: таймер позиции работает только пока он виден и трек играет.</summary>
    public void SetExpandActive(bool active)
    {
        _expandActive = active;
        UpdatePositionTimer();
    }

    private void UpdatePositionTimer()
    {
        if (_expandActive && _isPlaying)
        {
            SyncPosition();
            _positionTimer.Start();
        }
        else
        {
            _positionTimer.Stop();
        }
    }

    /// <summary>Считает текущую позицию от точки отсчёта.</summary>
    private void SyncPosition()
    {
        var position = _anchorPosition;

        if (_isPlaying)
            position += (DateTimeOffset.UtcNow - _anchorTime) * _playbackRate;

        if (position < TimeSpan.Zero)
            position = TimeSpan.Zero;

        if (Duration > TimeSpan.Zero && position > Duration)
            position = Duration;

        Position = position;
    }

    private void OnCurrentSessionChanged(
        GlobalSystemMediaTransportControlsSessionManager sender,
        CurrentSessionChangedEventArgs args)
    {
        _dispatcherQueue.TryEnqueue(
            () => _ = RefreshSessionAsync()
        );
    }

    private void OnSessionsChanged(
        GlobalSystemMediaTransportControlsSessionManager sender,
        SessionsChangedEventArgs args)
    {
        _dispatcherQueue.TryEnqueue(
            () => _ = RefreshSessionAsync()
        );
    }

    private async Task RefreshSessionAsync()
    {
        if (_manager is null)
            return;

        var session = _manager.GetCurrentSession();

        // Та же сессия (например, SessionsChanged из-за чужого плеера): ничего не изменилось
        if (ReferenceEquals(_session, session))
            return;

        if (_session is not null)
        {
            _session.MediaPropertiesChanged -= OnMediaPropertiesChanged;
            _session.PlaybackInfoChanged -= OnPlaybackInfoChanged;
            _session.TimelinePropertiesChanged -= OnTimelinePropertiesChanged;
        }

        _session = session;

        if (_session is not null)
        {
            _session.MediaPropertiesChanged += OnMediaPropertiesChanged;
            _session.PlaybackInfoChanged += OnPlaybackInfoChanged;
            _session.TimelinePropertiesChanged += OnTimelinePropertiesChanged;
        }

        if (_session is null)
        {
            IsAvailable = false;
            IsPlaying = false;
            Title = "Nothing playing";
            Artist = "";
            Cover = null;
            Position = TimeSpan.Zero;
            Duration = TimeSpan.Zero;
            return;
        }

        IsAvailable = true;

        await RefreshMediaPropertiesAsync();
        UpdatePlaybackInfo();
        UpdateTimeline();
    }

    private void OnMediaPropertiesChanged(
        GlobalSystemMediaTransportControlsSession sender,
        MediaPropertiesChangedEventArgs args)
    {
        _dispatcherQueue.TryEnqueue(
            () => _ = RefreshMediaPropertiesAsync()
        );
    }

    private void OnPlaybackInfoChanged(
        GlobalSystemMediaTransportControlsSession sender,
        PlaybackInfoChangedEventArgs args)
    {
        _dispatcherQueue.TryEnqueue(UpdatePlaybackInfo);
    }

    private void OnTimelinePropertiesChanged(
        GlobalSystemMediaTransportControlsSession sender,
        TimelinePropertiesChangedEventArgs args)
    {
        _dispatcherQueue.TryEnqueue(UpdateTimeline);
    }


    private async Task RefreshMediaPropertiesAsync()
    {
        var session = _session;
        if (session is null)
            return;

        int version = ++_mediaVersion;
        bool Stale() => version != _mediaVersion || !ReferenceEquals(_session, session);

        string title = "Unknown title";
        string artist = "";

        void Done()
        {
            if (!Stale())
                AnnounceTrack(title, artist, Cover);
        }

        try
        {
            var properties = await session.TryGetMediaPropertiesAsync();
            if (Stale()) return;

            bool hasTitle = !string.IsNullOrWhiteSpace(properties.Title);
            title = hasTitle ? properties.Title : "Unknown title";
            artist = properties.Artist ?? "";

            bool trackChanged = title != Title || artist != Artist;

            Title = title;
            Artist = artist;

            if (hasTitle)
                TrackSeen(title, artist);

            if (trackChanged)
                Cover = null;

            for (int attempt = 0; ; attempt++)
            {
                if (properties.Thumbnail is not null)
                {
                    var bitmap = await LoadCoverAsync(properties.Thumbnail);
                    if (Stale()) return;
                    Cover = bitmap;
                    Done();
                    return;
                }

                if (attempt >= 3)
                {
                    Done();               // обложки нет, шлём сигнал без неё
                    return;
                }

                await Task.Delay(500);
                if (Stale()) return;

                properties = await session.TryGetMediaPropertiesAsync();
                if (Stale()) return;
            }
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"Music properties failed: {ex.Message}");
            if (Stale()) return;
            Cover = null;
            Done();
        }
    }

    private static async Task<BitmapImage> LoadCoverAsync(global::Windows.Storage.Streams.IRandomAccessStreamReference thumbnail)
    {
        using var stream = await thumbnail.OpenReadAsync();

        // Только ширина: высота подстроится, пропорции обложки не искажаются
        var bitmap = new BitmapImage { DecodePixelWidth = 256 };

        await bitmap.SetSourceAsync(stream);
        return bitmap;
    }

    private void UpdatePlaybackInfo()
    {
        if (_session is null)
            return;

        var info = _session.GetPlaybackInfo();

        bool playing =
            info.PlaybackStatus ==
            GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing;

        _playbackRate = info.PlaybackRate ?? 1.0;

        if (playing != _isPlaying)
        {
            // Фиксируем позицию на момент смены play/pause, чтобы не было скачка
            SyncPosition();
            _anchorPosition = Position;
            _anchorTime = DateTimeOffset.UtcNow;

            IsPlaying = playing;
        }
    }

    private void UpdateTimeline()
    {
        if (_session is null)
            return;

        var timeline = _session.GetTimelineProperties();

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

        SyncPosition();
    }

    public Task PreviousAsync() => SendAsync(s => s.TrySkipPreviousAsync());

    public Task NextAsync() => SendAsync(s => s.TrySkipNextAsync());

    public Task TogglePlayPauseAsync() => SendAsync(s => s.TryTogglePlayPauseAsync());

    public Task StopAsync() => SendAsync(s => s.TryStopAsync());

    // Сессия могла закрыться между кликом и вызовом; исключение из async void-обработчика уронило бы приложение
    private async Task SendAsync(
        Func<GlobalSystemMediaTransportControlsSession, IAsyncOperation<bool>> command)
    {
        if (_session is not { } session)
            return;

        try
        {
            await command(session);
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"Music command failed: {ex.Message}");
        }
    }

    public void Dispose()
    {
        _positionTimer?.Stop();

        if (_manager is not null)
        {
            _manager.CurrentSessionChanged -= OnCurrentSessionChanged;
            _manager.SessionsChanged -= OnSessionsChanged;
        }

        if (_session is not null)
        {
            _session.MediaPropertiesChanged -= OnMediaPropertiesChanged;
            _session.PlaybackInfoChanged -= OnPlaybackInfoChanged;
            _session.TimelinePropertiesChanged -= OnTimelinePropertiesChanged;
        }
    }

    private void TrackSeen(string title, string artist)
    {
        string key = $"{title}\u0001{artist}";
        if (key == _lastTrack)
            return;

        _lastTrack = key;

        if (_baselineReady)
            _announcePending = true;
    }

    private void AnnounceTrack(string title, string artist, ImageSource? cover)
    {
        if (!_announcePending)
            return;

        _announcePending = false;

        _notifications?.Post(new DockNotification(
            Key: "track",
            Title: title,
            Subtitle: artist.Length > 0 ? artist : null,
            Glyph: "\uE189",
            Priority: NotificationPriority.Normal,
            Mode: NotificationMode.Transient,
            Duration: TimeSpan.FromSeconds(4),
            Image: cover));
    }
}