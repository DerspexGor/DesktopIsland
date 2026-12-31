using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml.Media.Imaging;
using Windows.Foundation;
using Windows.Media.Control;

namespace DesktopIsland.Extensions.Music;

public sealed partial class Controller : ExtensionController
{
    private bool _active;
    private readonly DispatcherQueue _dispatcherQueue;
    private readonly DispatcherQueueTimer _positionTimer;
    private TrackSignals? _signals;
    private int _activation;           // номер включения: отличает устаревший InitializeAsync
    private bool _expandActive;        // Expand на экране: только тогда нужна позиция
    public bool HasTimeline => Duration > TimeSpan.Zero;

    private IReadOnlyList<MediaSessionItem> _snapshot = [];    // новая ссылка только при смене списка
    public IReadOnlyList<MediaSessionItem> Sessions => _snapshot;
    private Task _activeLoad = Task.CompletedTask;     // загрузка метаданных активной сессии

    private GlobalSystemMediaTransportControlsSessionManager? _manager;
    private MediaSessionItem? _session;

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
            OnPropertyChanged(nameof(HasTimeline));
        }
    }

    private bool _pinned;      // плеер выбран вручную

    private readonly List<MediaSessionItem> _sessions = [];
    public int SessionCount => _sessions.Count;
    public int ActiveIndex => _session is null ? -1 : _sessions.IndexOf(_session);
    public bool HasMultipleSessions => _sessions.Count > 1;
    public bool IsPinned => _pinned;
    public BitmapImage? NextCover => CoverBehind(1);
    public BitmapImage? SecondNextCover => CoverBehind(2);
    public bool HasThirdSession => _sessions.Count > 2;

    private BitmapImage? CoverBehind(int offset) =>
        _session is not null && offset < _sessions.Count
            ? _sessions[(ActiveIndex + offset) % _sessions.Count].Cover
            : null;

    private void NotifyStack()
    {
        OnPropertyChanged(nameof(NextCover));
        OnPropertyChanged(nameof(SecondNextCover));
    }
    public MediaSessionItem? ActiveSession => _session;

    public string ActiveSourceName => _session?.SourceName ?? "";
    public string SessionPosition => $"{ActiveIndex + 1}/{SessionCount}";
    public string SwitcherTooltip => $"{ActiveSourceName} · {SessionPosition}";

    private MediaSessionItem? _scrubbing;      // чью позицию сейчас тянут
    private bool _canSeek;

    public bool CanSeek
    {
        get => _canSeek;
        private set => SetProperty(ref _canSeek, value);
    }

    private void UpdateCanSeek() =>
        CanSeek = _session is { CanSeek: true } && Duration > TimeSpan.Zero;

    public void BeginSeek() => _scrubbing = _session;

    public void EndSeek(double seconds)
    {
        if (_scrubbing is not { } session)
            return;

        _scrubbing = null;

        // Пока тянули, плеер сменился: чужую позицию не применяем
        if (ReferenceEquals(session, _session))
            _ = SeekAsync(session, TimeSpan.FromSeconds(seconds));
        else
            SyncPosition();
    }

    private async Task SeekAsync(MediaSessionItem session, TimeSpan position)
    {
        session.SetPosition(position);
        SyncPosition();

        try
        {
            await session.Source.TryChangePlaybackPositionAsync((session.StartTime + position).Ticks);
        }
        catch (Exception ex)
        {
            Log.Warn("Music seek failed", ex, throttleKey: "music-seek");
        }
    }

    public void SelectSession(MediaSessionItem session)
    {
        if (!_sessions.Contains(session))
            return;

        _pinned = true;
        SetActive(session, byUser: true);
        NotifySelection();
    }

    public void SelectPreviousSession() => SelectByOffset(-1);

    public void SelectNextSession() => SelectByOffset(1);

    public void SelectAutomatically()
    {
        _pinned = false;
        SetActive(PickDefault(), byUser: true);
        NotifySelection();
    }

    private void SelectByOffset(int step)
    {
        int count = _sessions.Count;

        if (count > 1)
            SelectSession(_sessions[(ActiveIndex + step + count) % count]);
    }

    private void NotifySelection()
    {
        OnPropertyChanged(nameof(Sessions));
        OnPropertyChanged(nameof(ActiveSession));
        OnPropertyChanged(nameof(SessionCount));
        OnPropertyChanged(nameof(ActiveIndex));
        OnPropertyChanged(nameof(HasMultipleSessions));
        OnPropertyChanged(nameof(IsPinned));
        OnPropertyChanged(nameof(ActiveSourceName));
        OnPropertyChanged(nameof(SessionPosition));
        OnPropertyChanged(nameof(SwitcherTooltip));
        OnPropertyChanged(nameof(HasThirdSession));
        NotifyStack();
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

    public string PlaybackGlyph => IsPlaying ? Glyphs.Pause : Glyphs.Play;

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
        _manager?.SessionsChanged -= OnSessionsChanged;
        _manager = null;

        // _session = null делает незавершённые RefreshMediaPropertiesAsync устаревшими (Stale)
        DisposeSessions();
        ClearState();
    }

    private void DisposeSessions()
    {
        foreach (var session in _sessions)
            session.Dispose();

        _sessions.Clear();
        _session = null;
        _pinned = false;
        _snapshot = [];
        NotifySelection();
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
            _manager.SessionsChanged += OnSessionsChanged;

            SyncSessions();
            await _activeLoad;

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
        // Пока тянут ползунок, таймер его не двигает
        if (_scrubbing is null)
            Position = _session?.GetPosition() ?? TimeSpan.Zero;
    }

    private void OnSessionsChanged(
        GlobalSystemMediaTransportControlsSessionManager sender,
        SessionsChangedEventArgs args) => Post(SyncSessions);

    /// <summary>Приводит список в соответствие с системным и проверяет активную сессию.</summary>
    private void SyncSessions()
    {
        if (_manager is null)
            return;

        var old = _sessions.ToDictionary(s => s.Id);
        var next = new List<MediaSessionItem>();
        var added = new List<MediaSessionItem>();

        foreach (var source in _manager.GetSessions())
        {
            string id = source.SourceAppUserModelId;

            // Две сессии одного приложения: берём первую
            if (next.Any(s => s.Id == id))
                continue;

            if (old.TryGetValue(id, out var item) && ReferenceEquals(item.Source, source))
            {
                old.Remove(id);
            }
            else
            {
                item = CreateSession(source);
                added.Add(item);
            }

            next.Add(item);
        }

        foreach (var gone in old.Values)
            gone.Dispose();

        _sessions.Clear();
        _sessions.AddRange(next);

        _snapshot = (MediaSessionItem[])[.. _sessions];

        foreach (var item in added)
        {
            item.UpdatePlaybackInfo();
            item.UpdateTimeline();
        }

        var active = _sessions.FirstOrDefault(s => s.Id == _session?.Id);

        if (active is null)
            _pinned = false;      // выбранный вручную плеер закрылся

        if (!_pinned && active is not { IsPlaying: true })
            active = added.FirstOrDefault(s => s.IsPlaying) ?? active;

        SetActive(active ?? PickDefault());

        // Остальным нужны только название и исполнитель
        foreach (var item in added.Where(s => !ReferenceEquals(s, _session)))
            _ = item.LoadMetadataAsync();

        NotifySelection();
    }

    private MediaSessionItem CreateSession(GlobalSystemMediaTransportControlsSession source)
    {
        var session = new MediaSessionItem(source, Post, Log);
        bool IsActive() => ReferenceEquals(_session, session);

        session.MetadataChanged += () =>
        {
            if (IsActive()) ApplyMetadata(session);
            else NotifyStack();
        };
        session.PlaybackChanged += () => { if (IsActive()) ApplyPlayback(session); };
        session.TimelineChanged += () => { if (IsActive()) ApplyTimeline(session); };
        session.TrackReady += () =>
        {
            if (IsActive())
                _signals?.Announce(session.Title, session.Artist, session.Cover);
        };
        session.Started += () =>
        {
            if (!_pinned && _session is not { IsPlaying: true })
            {
                SetActive(session);
                NotifySelection();
            }
        };

        return session;
    }

    private MediaSessionItem? PickDefault()
    {
        string? currentId = _manager?.GetCurrentSession()?.SourceAppUserModelId;

        return _sessions
            .OrderByDescending(s => s.IsPlaying)
            .ThenByDescending(s => s.Id == currentId)
            .FirstOrDefault();
    }

    private void SetActive(MediaSessionItem? session, bool byUser = false)
    {
        if (ReferenceEquals(_session, session))
            return;

        _session?.IsActive = false;

        _session = session;

        _session?.IsActive = true;

        if (session is null)
        {
            ClearState();
            return;
        }

        IsAvailable = true;
        ApplyPlayback(session);
        ApplyTimeline(session);

        _signals?.SilenceNext(byUser);

        // Уже загруженные название и обложку показываем сразу, чтобы стопка не мигала
        if (session.HasTitle)
            ApplyMetadata(session);

        _activeLoad = session.LoadMetadataAsync();
    }


    private void ApplyMetadata(MediaSessionItem session)
    {
        Title = session.Title;
        Artist = session.Artist;
        Cover = session.Cover;

        if (session.HasTitle)
            _signals?.Seen(session.Title, session.Artist);
    }

    private void ApplyPlayback(MediaSessionItem session)
    {
        IsPlaying = session.IsPlaying;
        SyncPosition();
        UpdateCanSeek();
    }

    private void ApplyTimeline(MediaSessionItem session)
    {
        Duration = session.Duration;
        SyncPosition();
        UpdateCanSeek();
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

    // Исключения SendAsync глотает сам, поэтому fire-and-forget безопасен
    public void Previous() => _ = SendAsync(s => s.TrySkipPreviousAsync());

    public void Next() => _ = SendAsync(s => s.TrySkipNextAsync());

    public void TogglePlayPause() => _ = SendAsync(s => s.TryTogglePlayPauseAsync());

    public void StopPlayback() => _ = SendAsync(s => s.TryStopAsync());

    // Сессия могла закрыться между кликом и вызовом; исключение из async void-обработчика уронило бы приложение
    private async Task SendAsync(
    Func<GlobalSystemMediaTransportControlsSession, IAsyncOperation<bool>> command)
    {
        if (_session?.Source is not { } source)
            return;

        try
        {
            await command(source);
        }
        catch (Exception ex)
        {
            Log.Warn("Music command failed", ex, throttleKey: "music-command");
        }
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
        _scrubbing = null;
        CanSeek = false;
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
