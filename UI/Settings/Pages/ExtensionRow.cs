using DesktopIsland.Extensions;
using DesktopIsland.Services;
using Microsoft.UI.Xaml;

namespace DesktopIsland.UI;

public sealed partial class ExtensionRow(IExtension extension) : ObservableBase
{
    private bool _enabled;
    public bool Enabled
    {
        get => _enabled;
        private set
        {
            if (SetProperty(ref _enabled, value))
            {
                OnPropertyChanged(nameof(NameOpacity));
                OnPropertyChanged(nameof(CanEdit));
            }
        }
    }

    private bool _signals;
    public bool Signals
    {
        get => _signals;
        private set => SetProperty(ref _signals, value);
    }

    private bool _isAmbient;
    public bool IsAmbient
    {
        get => _isAmbient;
        private set
        {
            if (SetProperty(ref _isAmbient, value))
                OnPropertyChanged(nameof(IsAmbientAvailable));
        }
    }

    public bool SupportsAmbient => Extension.SupportsAmbient;

    /// <summary>Умеет Ambient, но сейчас не в Dock.</summary>
    public bool IsAmbientAvailable => SupportsAmbient && !IsAmbient;

    private bool _isExpanded;
    public bool IsExpanded
    {
        get => _isExpanded;
        set
        {
            if (SetProperty(ref _isExpanded, value))
            {
                // Файл лога появляется при первой записи: наличие проверяем при раскрытии строки
                if (value)
                    RefreshLog();

                OnPropertyChanged(nameof(ContentVisibility));
                OnPropertyChanged(nameof(ExpandGlyph));
            }
        }
    }

    private bool _isFailed;
    public bool IsFailed
    {
        get => _isFailed;
        private set
        {
            if (!SetProperty(ref _isFailed, value))
                return;

            OnPropertyChanged(nameof(NameOpacity));
            OnPropertyChanged(nameof(CanEdit));
        }
    }

    /// <summary>Упавшее расширение включить нельзя: оно исключено до перезапуска.</summary>
    public bool CanEdit => !IsFailed || Enabled;

    public IExtension Extension { get; } = extension;

    public string Name => Extension.Name;

    public string Icon => Extension.Icon;

    /// <summary>Путь к ext-{id}.log. Файл может ещё не существовать.</summary>
    public string LogPath { get; } = AppLog.PathFor(extension.Id);

    public string LogFileName => Path.GetFileName(LogPath);

    private bool _hasLog;

    /// <summary>Файл лога существует: «Open log» доступна.</summary>
    public bool HasLog
    {
        get => _hasLog;
        private set => SetProperty(ref _hasLog, value);
    }

    public double NameOpacity => Enabled && !IsFailed ? 1 : 0.5;

    public Visibility ContentVisibility =>
        IsExpanded ? Visibility.Visible : Visibility.Collapsed;

    public string ExpandGlyph =>
        IsExpanded ? "\uE70E" : "\uE70D";

    public void Apply(bool enabled, bool signals, bool isAmbient, bool failed)
    {
        Enabled = enabled;
        Signals = signals;
        IsAmbient = isAmbient;
        IsFailed = failed;
    }

    private void RefreshLog() => HasLog = File.Exists(LogPath);
}
