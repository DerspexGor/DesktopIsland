using Microsoft.UI;
using Microsoft.UI.Xaml.Media;

namespace DesktopIsland.Extensions.Docker;

public sealed partial class ContainerItem(string id) : ObservableBase
{
    private static readonly Brush RunningBrush = new SolidColorBrush(ColorHelper.FromArgb(255, 108, 203, 95));
    private static readonly Brush StoppedBrush = new SolidColorBrush(ColorHelper.FromArgb(255, 142, 142, 147));

    private string _name = "";
    private string _fullName = "";
    private string _statusText = "";
    private string _cpuText = "";
    private string _memoryText = "";
    private bool _isRunning;
    private bool _isBusy;

    public string Id { get; } = id;

    public string Name { get => _name; private set => SetProperty(ref _name, value); }
    public string FullName { get => _fullName; private set => SetProperty(ref _fullName, value); }
    public string StatusText { get => _statusText; private set => SetProperty(ref _statusText, value); }
    public string CpuText { get => _cpuText; private set => SetProperty(ref _cpuText, value); }
    public string MemoryText { get => _memoryText; private set => SetProperty(ref _memoryText, value); }

    public bool IsRunning
    {
        get => _isRunning;
        private set
        {
            if (!SetProperty(ref _isRunning, value))
                return;

            OnPropertyChanged(nameof(StatusBrush));
            OnPropertyChanged(nameof(ActionGlyph));
            OnPropertyChanged(nameof(ActionTooltip));
        }
    }

    /// <summary>Идёт запуск или остановка: кнопка блокируется.</summary>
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
    public Brush StatusBrush => IsRunning ? RunningBrush : StoppedBrush;
    public string ActionGlyph => IsRunning ? "\uE71A" : "\uE768";
    public string ActionTooltip => IsRunning ? "Stop" : "Start";

    public void Update(ContainerInfo info)
    {
        Name = info.DisplayName;
        FullName = info.Name;
        StatusText = info.Status;
        IsRunning = info.State == "running";

        if (!IsRunning)
            ClearStats();
    }

    public void SetStats(ContainerStats stats)
    {
        CpuText = $"{stats.CpuPercent:0.#}%";
        MemoryText = FormatBytes(stats.MemoryBytes);
    }

    public void ClearStats()
    {
        CpuText = "";
        MemoryText = "";
    }

    private static string FormatBytes(long bytes) => bytes switch
    {
        >= 1L << 30 => $"{bytes / (double)(1L << 30):0.0} GB",
        >= 1L << 20 => $"{bytes / (double)(1L << 20):0} MB",
        _ => $"{bytes / 1024.0:0} KB"
    };
}