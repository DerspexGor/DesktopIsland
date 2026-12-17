using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml.Media.Imaging;
using Windows.Foundation;
using Windows.Media.Control;
using Windows.Storage.Streams;


namespace DesktopIsland.Extensions.Music;

public sealed partial class Controller : ExtensionController
{
    private bool _active;
    private readonly DispatcherQueue _dispatcherQueue;
    private readonly DispatcherQueueTimer _positionTimer;
    private TrackSignals? _signals;
    private int _mediaVersion;
    private int _activation;           // номер включения: отличает устаревший InitializeAsync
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
        _positionTimer.Interval = TimeSpan.FromMilliseconds(250);
        _positionTimer.Tick += (_, _) => SyncPosition();
    }

    protected override void OnAttached()
    {
        Host.ExpandShowingChanged += SetExpandActive;
        Host.EnabledChanged += OnEnabledChanged;

        if (Host.IsEnabled)
            Activate();
    }

    private void OnEnabledChanged(bool enabled)
    {
        if (enabled) Activate();
        else Deactivate();
    }

    private void Activate()
    {
        if (_active) return;
        _active = true;

        // Заново: базовая линия сбрасывается, после включения сигнал о текущем треке не нужен
        _signals = new TrackSignals(Host);
        _ = InitializeAsync(++_activation);
    }

    private void Deactivate()
    {
        if (!_active) return;
        _active = false;

        _activation++;      // незавершённый InitializeAsync устарел
        _positionTimer.Stop();

        if (_manager is not null)
        {
            _manager.CurrentSessionChanged -= OnCurrentSessionChanged;
            _manager.SessionsChanged -= OnSessionsChanged;
            _manager = null;
        }

        // _session = null делает незавершённые RefreshMediaPropertiesAsync устаревшими (Stale)
        DetachSession();
        ClearState();
    }

    private async Task InitializeAsync(int activation)
    {
        try
        {
            var manager = await GlobalSystemMediaTransportControlsSessionManager.RequestAsync();

            if (!_active)               // выключили, пока ждали
                return;

            if (activation != _activation)
                return;                 // выключили и снова включили, пока ждали

            _manager = manager;
            _manager.CurrentSessionChanged += OnCurrentSessionChanged;
            _manager.SessionsChanged += OnSessionsChanged;

            await RefreshSessionAsync();

            if (_active && activation == _activation)
                _signals?.MarkBaselineReady();
        }
        catch (Exception ex)
        {
            if (activation != _activation)
                return;

            Log.Error("Music init failed", ex);
            IsAvailable = false;
            Title = "Music unavailable";
        }
    }

    /// <summary>Expand на экране: таймер позиции работает только пока он виден и трек играет.</summary>
    private void SetExpandActive(bool active)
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
        Post(() => _ = RunGuardedAsync(RefreshSessionAsync));
    }

    private void OnSessionsChanged(
        GlobalSystemMediaTransportControlsSessionManager sender,
        SessionsChangedEventArgs args)
    {
        Post(() => _ = RunGuardedAsync(RefreshSessionAsync));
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
            DetachSession();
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
            ClearState();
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
        Post(() => _ = RunGuardedAsync(RefreshMediaPropertiesAsync));
    }

    private void OnPlaybackInfoChanged(
        GlobalSystemMediaTransportControlsSession sender,
        PlaybackInfoChangedEventArgs args)
    {
        Post(UpdatePlaybackInfo);
    }

    private void OnTimelinePropertiesChanged(
        GlobalSystemMediaTransportControlsSession sender,
        TimelinePropertiesChangedEventArgs args)
    {
        Post(UpdateTimeline);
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
                _signals?.Announce(title, artist, Cover);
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
                _signals?.Seen(title, artist);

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
            Log.Warn("Music properties failed", ex, throttleKey: "music-props");
            if (Stale()) return;
            Cover = null;
            Done();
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

    /// <summary>
    /// Колбэки WinRT приходят не на UI-потоке. Исключение в диспетчере без обработчика роняет приложение,
    /// а сессия могла закрыться между событием и вызовом, поэтому ошибки пишутся в лог расширения.
    /// </summary>
    private void Post(Action action) =>
        _dispatcherQueue.TryEnqueue(() =>
        {
            if (!_active)
                return;

            try
            {
                action();
            }
            catch (Exception ex)
            {
                Log.Warn("Music update failed", ex, throttleKey: "music-update");
            }
        });

    private async Task RunGuardedAsync(Func<Task> work)
    {
        try
        {
            await work();
        }
        catch (Exception ex)
        {
            Log.Warn("Music update failed", ex, throttleKey: "music-update");
        }
    }

    // Исключения SendAsync глотает сам, поэтому fire-and-forget безопасен
    public void Previous() => _ = SendAsync(s => s.TrySkipPreviousAsync());

    public void Next() => _ = SendAsync(s => s.TrySkipNextAsync());

    public void TogglePlayPause() => _ = SendAsync(s => s.TryTogglePlayPauseAsync());

    public void StopPlayback() => _ = SendAsync(s => s.TryStopAsync());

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
            Log.Warn("Music command failed", ex, throttleKey: "music-command");
        }
    }

    private void DetachSession()
    {
        if (_session is null)
            return;

        _session.MediaPropertiesChanged -= OnMediaPropertiesChanged;
        _session.PlaybackInfoChanged -= OnPlaybackInfoChanged;
        _session.TimelinePropertiesChanged -= OnTimelinePropertiesChanged;
        _session = null;
    }

    private void ClearState()
    {
        IsAvailable = false;
        IsPlaying = false;
        Title = "Nothing playing";
        Artist = "";
        Cover = null;
        Position = TimeSpan.Zero;
        Duration = TimeSpan.Zero;
    }

    protected override void OnDispose()
    {
        if (IsAttached)
        {
            Host.ExpandShowingChanged -= SetExpandActive;
            Host.EnabledChanged -= OnEnabledChanged;
        }

        Deactivate();
    }
}
