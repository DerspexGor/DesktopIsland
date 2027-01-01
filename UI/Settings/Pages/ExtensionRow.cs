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
        set { if (value != Enabled) ToggleRequested?.Invoke(this, value); }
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

    /// <summary>Включение и выключение делает страница: нужно загрузить или выгрузить код.</summary>
    public Action<ExtensionRow, bool>? ToggleRequested { get; set; }

    /// <summary>Вернуть тумблер к фактическому состоянию (отмена, ошибка).</summary>
    public void ResetToggle() => OnPropertyChanged(nameof(EnabledInput));

    private string _stateBadge = "";

    /// <summary>«Error» или «Incompatible».</summary>
    public string StateBadge
    {
        get => _stateBadge;
        private set => SetProperty(ref _stateBadge, value);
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

    /// <summary>Упавшее нельзя включить заново до перезапуска, несовместимое и с ошибкой manifest вообще.</summary>
    public bool CanEdit => Pending?.Kind != OperationKind.Uninstall && (IsStub
        ? Plugin is { Problem: null } && !PluginStore.NeedsRestart(Plugin)
        : !IsFailed || Enabled);

    // ───────────── Plugin ─────────────

    /// <summary>null: расширение из самого приложения.</summary>
    public PluginInfo? Plugin { get; set; }

    /// <summary>Не загружено: только тумблер, лог и папка.</summary>
    public bool IsStub => Extension is PluginStub;

    public Visibility SettingsVisibility => IsStub ? Visibility.Collapsed : Visibility.Visible;
    public Visibility PluginVisibility => Plugin is null ? Visibility.Collapsed : Visibility.Visible;
    public string PluginTitle => $"{(Plugin?.Bundled == true ? "Official" : "External")} extension {Plugin?.Version}";
    public string PluginFolder => Plugin?.Folder ?? "";

    /// <summary>Отложенная операция и сохранённая версия: читаются один раз при построении строки.</summary>
    public ExtensionOperation? Pending { get; set; }
    public IReadOnlyList<string> Backups { get; set; } = [];

    public string Author => Plugin?.Author is { } author ? $"by {author}" : "";
    public string Description => Plugin?.Description ?? "";
    public Uri? Website => Plugin?.Website;

    public Visibility AuthorVisibility => Author.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
    public Visibility DescriptionVisibility => Description.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
    public Visibility WebsiteVisibility => Website is null ? Visibility.Collapsed : Visibility.Visible;

    public string PluginBadge =>
        Pending is not null ? (Pending.Kind == OperationKind.Uninstall ? "Pending uninstall" : "Pending update")
        : Plugin is not null && PluginStore.NeedsRestart(Plugin) ? "Restart to update"
        : "";

    // Официальные пока ставит и удаляет только установщик приложения
    private bool IsUserPlugin => Plugin is { Bundled: false };

    public Visibility UninstallVisibility => IsUserPlugin && Pending is null ? Visibility.Visible : Visibility.Collapsed;
    public Visibility RestoreVisibility => IsUserPlugin && Pending is null && Backups.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
    public Visibility UpdateVisibility => UninstallVisibility;
    public Visibility CancelVisibility => Pending is not null ? Visibility.Visible : Visibility.Collapsed;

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

    public void Apply(bool enabled, bool signals, bool showInDock, bool isAmbient,
        string? badge = null, string title = "", string message = "")
    {
        Enabled = enabled;
        Signals = signals;
        IsAmbient = isAmbient;
        ShowInDock = showInDock;

        StateBadge = badge ?? "";
        FailureTitle = title;
        FailureMessage = message;
        IsFailed = badge is not null;
    }

    private void RefreshLog() => HasLog = File.Exists(LogPath);
}
