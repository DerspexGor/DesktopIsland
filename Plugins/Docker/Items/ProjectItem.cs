using System.Collections.ObjectModel;

namespace DesktopIsland.Extensions.Docker;

/// <summary>Группа контейнеров одного compose-проекта.</summary>
public sealed partial class ProjectItem(string name, bool isCompose) : ObservableBase
{
    private bool _isBusy;
    public string Name { get; } = name;
    public bool IsCompose { get; } = isCompose;

    public ObservableCollection<ContainerItem> Containers { get; } = [];

    public bool IsBusy
    {
        get => _isBusy;
        set
        {
            if (SetProperty(ref _isBusy, value))
                OnPropertyChanged(nameof(IsIdle));
        }
    }

    public bool IsIdle => !IsBusy;

    public bool AllRunning { get; private set; }
    public string Summary { get; private set; } = "0/0";
    public string GroupGlyph => AllRunning ? Glyphs.StopSolid : Glyphs.PlaySolid;
    public string GroupTooltip => AllRunning ? "Stop all" : "Start all";

    /// <summary>Контейнеры поменялись: пересчитать производные свойства, уведомляя только об изменившихся.</summary>
    public void NotifyChanged()
    {
        int running = Containers.Count(c => c.IsRunning);
        bool allRunning = Containers.Count > 0 && running == Containers.Count;
        string summary = $"{running}/{Containers.Count}";

        if (summary != Summary)
        {
            Summary = summary;
            OnPropertyChanged(nameof(Summary));
        }

        if (allRunning != AllRunning)
        {
            AllRunning = allRunning;
            OnPropertyChanged(nameof(AllRunning));
            OnPropertyChanged(nameof(GroupGlyph));
            OnPropertyChanged(nameof(GroupTooltip));
        }
    }
}
