using DesktopIsland.Extensions;
using Microsoft.UI.Xaml;

namespace DesktopIsland.UI;

public sealed partial class ExtensionRow(IExtension extension) : ObservableBase
{
    private bool _enabled;
    private bool _signals;
    private bool _isAmbient;
    private bool _isExpanded;

    public IExtension Extension { get; } = extension;

    public string Name => Extension.Name;

    public string Icon => Extension.Icon;

    public bool Enabled
    {
        get => _enabled;
        private set
        {
            if (SetProperty(ref _enabled, value))
                OnPropertyChanged(nameof(NameOpacity));
        }
    }

    public double NameOpacity => Enabled ? 1 : 0.5;

    public bool Signals
    {
        get => _signals;
        private set => SetProperty(ref _signals, value);
    }

    public bool IsAmbient
    {
        get => _isAmbient;
        private set => SetProperty(ref _isAmbient, value);
    }

    public bool IsExpanded
    {
        get => _isExpanded;
        set
        {
            if (SetProperty(ref _isExpanded, value))
            {
                OnPropertyChanged(nameof(ContentVisibility));
                OnPropertyChanged(nameof(ExpandGlyph));
            }
        }
    }

    public Visibility ContentVisibility =>
        IsExpanded ? Visibility.Visible : Visibility.Collapsed;

    public string ExpandGlyph =>
        IsExpanded ? "\uE70E" : "\uE70D";

    public void Apply(
        bool enabled,
        bool signals,
        bool isAmbient)
    {
        Enabled = enabled;
        Signals = signals;
        IsAmbient = isAmbient;
    }
}
