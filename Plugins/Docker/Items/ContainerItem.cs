using Microsoft.UI;
using Microsoft.UI.Xaml.Media;
using System.Text.RegularExpressions;

namespace DesktopIsland.Extensions.Docker;

public sealed partial class ContainerItem(string id, ProjectItem project) : ObservableBase
{
    private static readonly Brush RunningBrush = new SolidColorBrush(ColorHelper.FromArgb(255, 108, 203, 95));
    private static readonly Brush StartingBrush = new SolidColorBrush(ColorHelper.FromArgb(255, 252, 185, 0));
    private static readonly Brush FailedBrush = new SolidColorBrush(ColorHelper.FromArgb(255, 255, 99, 97));
    private static readonly Brush StoppedBrush = new SolidColorBrush(ColorHelper.FromArgb(255, 142, 142, 147));

    public string Id { get; } = id;
    public ProjectItem Project { get; } = project;
    private string _name = "";
    public string Name { get => _name; private set => SetProperty(ref _name, value); }
    private string _fullName = "";
    public string FullName { get => _fullName; private set => SetProperty(ref _fullName, value); }
    private string _statusText = "";
    public string StatusText { get => _statusText; private set => SetProperty(ref _statusText, value); }
    private string _cpuText = "";
    public string CpuText { get => _cpuText; private set => SetProperty(ref _cpuText, value); }
    private string _memoryText = "";
    public string MemoryText { get => _memoryText; private set => SetProperty(ref _memoryText, value); }
    private bool _isRunning;
    private bool _isBusy;

    public bool IsRunning
    {
        get => _isRunning;
        private set
        {
            if (!SetProperty(ref _isRunning, value))
                return;

            NotifyHover();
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
            if (!SetProperty(ref _isBusy, value))
                return;

            OnPropertyChanged(nameof(IsIdle));
            NotifyHover();
        }
    }

    public bool IsIdle => !IsBusy;

    private Brush _statusBrush = StoppedBrush;
    public Brush StatusBrush { get => _statusBrush; private set => SetProperty(ref _statusBrush, value); }

    private string _shortStatus = "";
    public string ShortStatus { get => _shortStatus; private set => SetProperty(ref _shortStatus, value); }

    public string Details => $"{FullName}\n{StatusText}";

    private bool _isHovered;
    public bool IsHovered
    {
        get => _isHovered;
        set
        {
            if (SetProperty(ref _isHovered, value))
                NotifyHover();
        }
    }

    public bool ShowRestart => IsHovered && IsRunning && IsIdle;
    public bool ShowMetrics => !ShowRestart;

    private void NotifyHover()
    {
        OnPropertyChanged(nameof(ShowRestart));
        OnPropertyChanged(nameof(ShowMetrics));
    }
    public string ActionGlyph => IsRunning ? Glyphs.StopSolid : Glyphs.PlaySolid;
    public string ActionTooltip => IsRunning ? "Stop" : "Start";

    public void Update(ContainerInfo info)
    {
        Name = info.DisplayName;
        FullName = info.Name;
        StatusText = info.Status;
        IsRunning = info.State == "running";
        StatusBrush = PickBrush(info.State, info.Status);
        ShortStatus = Shorten(info.State, info.Status);
        OnPropertyChanged(nameof(Details));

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

    // 130, 137, 143: обычная остановка по сигналу, не ошибка
    private static Brush PickBrush(string state, string status) => state switch
    {
        "running" when status.Contains("(unhealthy)") => FailedBrush,
        "running" when status.Contains("(health: starting)") => StartingBrush,
        "running" => RunningBrush,
        "restarting" or "paused" => StartingBrush,
        "dead" => FailedBrush,
        "exited" when ExitCode(status) is not ("0" or "130" or "137" or "143") => FailedBrush,
        _ => StoppedBrush
    };

    private static string ExitCode(string status) => Regex.Match(status, @"\((\d+)\)").Groups[1].Value;

    /// <summary>"Up 3 hours (healthy)" → "3h", "Exited (1) 5 minutes ago" → "exit 1 · 5m".</summary>
    private static string Shorten(string state, string status)
    {
        var m = Regex.Match(status, @"(Less than a|About an?|\d+) (second|minute|hour|day|week|month|year)");
        string age = "";

        if (m.Success)
        {
            string count = int.TryParse(m.Groups[1].Value, out int n) ? n.ToString() : "1";
            string unit = m.Groups[2].Value == "month" ? "mo" : m.Groups[2].Value[..1];
            age = count + unit;
        }

        return state switch
        {
            "running" => age,
            "exited" => $"exit {ExitCode(status)} · {age}",
            _ => state
        };
    }

    private static string FormatBytes(long bytes) => bytes switch
    {
        >= 1L << 30 => $"{bytes / (double)(1L << 30):0.0} GB",
        >= 1L << 20 => $"{bytes / (double)(1L << 20):0} MB",
        _ => $"{bytes / 1024.0:0} KB"
    };
}