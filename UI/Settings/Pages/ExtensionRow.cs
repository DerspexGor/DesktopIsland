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
                OnPropertyChanged(nameof(EnabledInput));
            }
        }
    }

    private bool _signals;
    public bool Signals
    {
        get => _signals;
        private set {
            if (SetProperty(ref _signals, value))
            {
                OnPropertyChanged(nameof(SignalsInput));
            }
        }
    }

    private bool _showInDock;
    public bool ShowInDock
    {
        get => _showInDock;
        private set
        {
            if (SetProperty(ref _showInDock, value))
            {
                OnPropertyChanged(nameof(IsAmbientAvailable));
                OnPropertyChanged(nameof(ShowInDockInput));
            }
        }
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
    /// <summary>Умеет Ambient и разрешено в Dock, но сейчас не там.</summary>
    public bool IsAmbientAvailable => SupportsAmbient && ShowInDock && !IsAmbient;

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

    // Для TwoWay-привязки тумблеров; Apply пишет в основные свойства и настройки не трогает
    public bool EnabledInput
    {
        get => Enabled;
        set { if (value != Enabled) Edit(s => s.Enabled = value); }
    }

    public bool SignalsInput
    {
        get => Signals;
        set { if (value != Signals) Edit(s => s.Signals = value); }
    }

    public bool ShowInDockInput
    {
        get => ShowInDock;
        set { if (value != ShowInDock) Edit(s => s.ShowInDock = value); }
    }

    private void Edit(Action<ExtensionSettings> change)
    {
        if (IsStub)
            return;

        App.Instance.Settings.Update(a => change(a.Extensions.First(s => s.Id == Extension.Id)));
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

    private string _failureTitle = "";

    /// <summary>«Failed in CreateDockView at 11:02:08»: где и когда. Пусто, если расширение не упало.</summary>
    public string FailureTitle
    {
        get => _failureTitle;
        private set => SetProperty(ref _failureTitle, value);
    }

    private string _failureMessage = "";

    /// <summary>Причина сбоя: первая строка сообщения исключения. Полный стек в ext-{id}.log.</summary>
    public string FailureMessage
    {
        get => _failureMessage;
        private set => SetProperty(ref _failureMessage, value);
    }

    /// <summary>Упавшее расширение включить нельзя: оно исключено до перезапуска.</summary>
    public bool CanEdit => !IsStub && (!IsFailed || Enabled);

    // ───────────── External extension ─────────────

    /// <summary>null: расширение встроенное.</summary>
    public PluginInfo? Plugin { get; set; }

    /// <summary>Не подключено: переключатель выключен и серый, настроек нет.</summary>
    public bool IsStub => Extension is PluginStub;

    public Visibility SettingsVisibility => IsStub ? Visibility.Collapsed : Visibility.Visible;
    public Visibility PluginVisibility => Plugin is null ? Visibility.Collapsed : Visibility.Visible;
    public string PluginTitle => $"External extension {Plugin?.Version}";
    public string PluginFolder => Plugin?.Folder ?? "";
    public string PluginAction => Plugin?.Approved == true ? "Deactivate" : "Activate";

    public Visibility ActivateVisibility => Plugin is { Approved: false } ? Visibility.Visible : Visibility.Collapsed;
    public Visibility DeactivateVisibility => Plugin is { Approved: true } ? Visibility.Visible : Visibility.Collapsed;

    public string PluginBadge =>
        Plugin is null ? ""
        : PluginStore.NeedsRestart(Plugin) ? "Restart to update"
        : IsStub && PluginStore.IsInMemory(Plugin) ? "In memory"
        : "";

    public Visibility PluginBadgeVisibility => PluginBadge.Length > 0 ? Visibility.Visible : Visibility.Collapsed;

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
        IsExpanded ? Glyphs.ChevronUp : Glyphs.ChevronDown;

    public void Apply(bool enabled, bool signals, bool showInDock, bool isAmbient, ExtensionFailure? failure)
    {
        Enabled = enabled;
        Signals = signals;
        IsAmbient = isAmbient;
        ShowInDock = showInDock;

        FailureTitle = failure is null ? "" : $"Failed in {failure.Where} at {failure.Time:HH:mm:ss}";
        FailureMessage = failure?.Message ?? "";
        IsFailed = failure is not null;
    }

    private void RefreshLog() => HasLog = File.Exists(LogPath);
}
