using DesktopIsland.Extensions;
using Microsoft.UI.Dispatching;

namespace DesktopIsland.Services;

/// <summary>Арбитраж сигналов Dock. Только логика, без UI. Работает на UI-потоке.</summary>
public sealed class NotificationHub
{
    private const int MaxQueue = 5;
    private static readonly TimeSpan DefaultDuration = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan SoftPersistentDuration = TimeSpan.FromSeconds(10);

    private sealed record Entry(DockNotification Item, long Seq);
    
    private readonly DispatcherQueueTimer _timer;
    private readonly List<Entry> _persistent = [];
    private readonly List<Entry> _queue = [];
    private Entry? _transient;
    private long _seq;

    public NotificationHub()
    {
        _timer = DispatcherQueue.GetForCurrentThread().CreateTimer();
        _timer.IsRepeating = false;
        _timer.Tick += (_, _) => Advance();
    }

    public event Action? Changed;

    /// <summary>Что показывать сейчас. null: Dock показывает Ambient.</summary>
    public DockNotification? Current =>
        _transient?.Item ?? Top(_persistent)?.Item;

    /// <summary>Бейдж «+N»: остальные Persistent, которые не поместились.</summary>
    public int ExtraCount =>
        _transient is null ? Math.Max(_persistent.Count - 1, 0) : _persistent.Count;

    public void Post(DockNotification n)
    {
        if (n.Mode == NotificationMode.Persistent && n.Priority < NotificationPriority.High)
        {
            n = n with
            {
                Mode = NotificationMode.Transient,
                Duration = n.Duration ?? SoftPersistentDuration
            };
        }

        var entry = new Entry(n, ++_seq);

        if (n.Mode == NotificationMode.Persistent)
        {
            Remove(_persistent, n.Key);
            _persistent.Add(entry);
            Changed?.Invoke();
            return;
        }

        // Тот же Key заменяет, в том числе показываемый сейчас
        Remove(_persistent, n.Key);

        if (_transient?.Item.Key == n.Key)
        {
            Show(entry);
            return;
        }

        Remove(_queue, n.Key);

        bool busy = _transient is not null || _persistent.Count > 0;
        if (n.Priority == NotificationPriority.Low && busy)
            return;

        if (_transient is null)
        {
            Show(entry);
        }
        else if (n.Priority > _transient.Item.Priority)
        {
            Enqueue(_transient);   // вытесненный вернётся из очереди
            Show(entry);
        }
        else
        {
            Enqueue(entry);        // равный приоритет не вытесняет
        }
    }

    public void Withdraw(string key)
    {
        bool changed = Remove(_persistent, key) | Remove(_queue, key);

        if (_transient?.Item.Key == key)
        {
            Advance();
            return;
        }

        if (changed)
            Changed?.Invoke();
    }

    /// <summary>Снимает сигналы, чей Key начинается с prefix. persistentOnly: только Persistent.</summary>
    public void WithdrawPrefix(string prefix, bool persistentOnly = false)
    {
        bool Match(Entry e) => e.Item.Key.StartsWith(prefix, StringComparison.Ordinal);

        bool changed = _persistent.RemoveAll(Match) > 0;

        if (!persistentOnly)
        {
            changed |= _queue.RemoveAll(Match) > 0;

            if (_transient is not null && Match(_transient))
            {
                Advance();      // сам вызовет Changed
                return;
            }
        }

        if (changed)
            Changed?.Invoke();
    }

    /// <summary>Hover по Dock: таймер на паузу.</summary>
    public void Pause() => _timer.Stop();

    public void Resume()
    {
        if (_transient is not null)
            _timer.Start();
    }

    private void Show(Entry entry)
    {
        _transient = entry;
        _timer.Stop();
        _timer.Interval = entry.Item.Duration ?? DefaultDuration;
        _timer.Start();
        Changed?.Invoke();
    }

    /// <summary>Текущий Transient закончился: берём следующий из очереди или возвращаем Persistent/Ambient.</summary>
    private void Advance()
    {
        _timer.Stop();
        _transient = null;

        var next = _queue
            .OrderByDescending(e => e.Item.Priority)
            .ThenBy(e => e.Seq)
            .FirstOrDefault();

        if (next is not null)
        {
            _queue.Remove(next);
            Show(next);
            return;
        }

        Changed?.Invoke();
    }

    private void Enqueue(Entry entry)
    {
        _queue.Add(entry);

        if (_queue.Count > MaxQueue)
        {
            var drop = _queue
                .OrderBy(e => e.Item.Priority)
                .ThenBy(e => e.Seq)
                .First();
            _queue.Remove(drop);
        }
    }

    private static Entry? Top(List<Entry> list) => list
        .OrderByDescending(e => e.Item.Priority)
        .ThenByDescending(e => e.Seq)
        .FirstOrDefault();

    private static bool Remove(List<Entry> list, string key) =>
        list.RemoveAll(e => e.Item.Key == key) > 0;
}