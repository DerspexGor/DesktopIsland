using DesktopIsland.Extensions;
using Microsoft.UI.Dispatching;
using System.Diagnostics;

namespace DesktopIsland.Services;

/// <summary>
/// Выбор Ambient для Dock: первое по порядку из Settings включённое расширение, у которого есть что показать.
/// Потеря HasAmbient сглаживается AmbientGrace расширения: короткие провалы выбор не меняют. UI-поток.
/// </summary>
public sealed class AmbientService : IDisposable
{
    private sealed class Entry(IExtension extension)
    {
        public IExtension Extension { get; } = extension;
        public bool Active { get; set; }                    // с учётом grace
        public DispatcherQueueTimer? GraceTimer { get; set; }
        public Action? Handler { get; set; }
    }

    private readonly Dictionary<IExtension, Entry> _entries;
    private readonly Func<IReadOnlyList<IExtension>> _activeExtensions;
    private readonly SettingsService _settings;
    private readonly ExtensionRuntime _runtime;
    private readonly DispatcherQueue _ui = DispatcherQueue.GetForCurrentThread();

    /// <summary>Выбранное Ambient-расширение. null: показывать нечего.</summary>
    public IExtension? Current { get; private set; }

    public event Action? Changed;

    public AmbientService(
        IEnumerable<IExtension> extensions,
        SettingsService settings,
        ExtensionRuntime runtime,
        Func<IReadOnlyList<IExtension>> activeExtensions)
    {
        _settings = settings;
        _runtime = runtime;
        _activeExtensions = activeExtensions;
        _entries = extensions.ToDictionary(e => e, e => new Entry(e));

        foreach (var entry in _entries.Values)
            Subscribe(entry);

        _settings.Changed += OnSettingsChanged;
        _runtime.Changed += Recompute;      // расширение признано упавшим: пересчёт уже после выхода из стека сбоя
        Recompute();
    }

    private void Subscribe(Entry entry)
    {
        entry.Handler = () => OnAmbientChanged(entry);
        entry.Extension.AmbientChanged += entry.Handler;
        ApplyRaw(entry);
    }

    public void Add(IExtension extension)
    {
        var entry = new Entry(extension);
        _entries[extension] = entry;
        Subscribe(entry);
        Recompute();
    }

    public void Remove(IExtension extension)
    {
        if (!_entries.Remove(extension, out var entry))
            return;

        entry.GraceTimer?.Stop();

        if (entry.Handler is not null)
            extension.AmbientChanged -= entry.Handler;

        Recompute();
    }

    private void OnAmbientChanged(Entry entry)
    {
        // Мы внутри события расширения: исключение приложения (подписчики Changed) не должно
        // вылететь в код расширения и записаться как его сбой
        try
        {
            ApplyRaw(entry);
            Recompute();
        }
        catch (Exception ex)
        {
            AppLog.Error($"Ambient update after '{entry.Extension.Id}' AmbientChanged failed", ex, throttleKey: "ambient-update");
        }
    }

    /// <summary>Порядок или включённость поменялись: выключенные сбрасываем, остальные сверяем с HasAmbient.</summary>
    private void OnSettingsChanged()
    {
        var active = _activeExtensions();

        foreach (var entry in _entries.Values)
        {
            if (active.Contains(entry.Extension))
            {
                ApplyRaw(entry);
            }
            else
            {
                entry.GraceTimer?.Stop();
                entry.Active = false;
            }
        }

        Recompute();
    }

    /// <summary>Появление Ambient мгновенное. Потеря: Active держится до конца grace.</summary>
    private void ApplyRaw(Entry entry)
    {
        if (ReadHasAmbient(entry.Extension))
        {
            entry.GraceTimer?.Stop();
            entry.Active = true;
        }
        else if (entry.Active)
        {
            StartGrace(entry);
        }
    }

    private void StartGrace(Entry entry)
    {
        var grace = ReadGrace(entry.Extension);

        if (grace <= TimeSpan.Zero)
        {
            entry.Active = false;
            return;
        }

        if (entry.GraceTimer is { IsRunning: true })
            return;

        if (entry.GraceTimer is null)
        {
            var timer = _ui.CreateTimer();
            timer.IsRepeating = false;
            timer.Tick += (_, _) => OnGraceElapsed(entry);
            entry.GraceTimer = timer;
        }

        Debug.WriteLine($"[Ambient] {entry.Extension.Id}: lost, grace {grace.TotalSeconds:0} s");

        entry.GraceTimer.Interval = grace;
        entry.GraceTimer.Start();
    }

    private bool ReadHasAmbient(IExtension extension)
    {
        try { return extension.HasAmbient; }
        catch (Exception ex)
        {
            App.Instance.MarkFailed(extension, "HasAmbient", ex);
            return false;
        }
    }

    private static TimeSpan ReadGrace(IExtension extension)
    {
        try { return extension.AmbientGrace; }
        catch (Exception ex)
        {
            App.Instance.MarkFailed(extension, "AmbientGrace", ex);
            return TimeSpan.Zero;
        }
    }

    private void OnGraceElapsed(Entry entry)
    {
        entry.GraceTimer?.Stop();

        if (ReadHasAmbient(entry.Extension))
            return;

        entry.Active = false;
        Recompute();
    }

    private void Recompute()
    {
        var next = _activeExtensions()
            .FirstOrDefault(e => _entries[e].Active && _settings.For(e.Id).ShowInDock);

        if (ReferenceEquals(next, Current))
            return;

        Current = next;
        AppLog.Info($"Ambient: {next?.Id ?? "none"}");
        Changed?.Invoke();
    }

    public void Dispose()
    {
        _settings.Changed -= OnSettingsChanged;
        _runtime.Changed -= Recompute;

        foreach (var entry in _entries.Values)
        {
            entry.GraceTimer?.Stop();

            if (entry.Handler is not null)
                entry.Extension.AmbientChanged -= entry.Handler;
        }
    }
}
