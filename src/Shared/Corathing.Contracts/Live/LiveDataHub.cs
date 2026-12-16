using System.Diagnostics;

namespace Corathing.Contracts.Live;

/// <summary>
/// <see cref="ILiveDataSource"/> 의 공통 동작: 포인트 목록, 최근 값, 이력, 구독(참조 카운트), 스레드 넘기기.
/// 데이터소스는 <see cref="Publish(IReadOnlyList{LivePointUpdate})"/> 만 부르면 되고,
/// 첫 구독에 <c>onStart</c>, 마지막 구독 해제에 <c>onStop</c> 이 불린다.
/// <para>
/// 상태는 첫 구독을 한 스레드의 <see cref="SynchronizationContext"/> 에서만 바뀐다.
/// 다른 스레드에서 Publish 하면 그쪽으로 넘겨서 처리한다 (UI 프레임워크에 의존하지 않음).
/// </para>
/// </summary>
public sealed class LiveDataHub
{
    private readonly Action _onStart;
    private readonly Action _onStop;
    private readonly List<Subscription> _subscriptions = new();
    private readonly Dictionary<string, LiveValue> _latest = new(StringComparer.Ordinal);
    private readonly Dictionary<string, LiveHistory<LiveValue>> _history = new(StringComparer.Ordinal);
    private IReadOnlyList<LivePointInfo> _points = [];
    private SynchronizationContext? _context;
    private int _historyCapacity;

    public LiveDataHub(Action? onStart = null, Action? onStop = null, int historyCapacity = 60)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(historyCapacity, 1);
        _onStart = onStart ?? (() => { });
        _onStop = onStop ?? (() => { });
        _historyCapacity = historyCapacity;
    }

    public event EventHandler? PointsChanged;

    public IReadOnlyList<LivePointInfo> Points => _points;

    /// <summary>
    /// 구독자가 있어서 데이터소스가 값을 갱신해야 하는 상태.
    /// </summary>
    public bool IsActive => _subscriptions.Count > 0;

    public int SubscriberCount => _subscriptions.Count;

    public int HistoryCapacity
    {
        get => _historyCapacity;
        set
        {
            ArgumentOutOfRangeException.ThrowIfLessThan(value, 1);
            if (_historyCapacity == value)
                return;
            _historyCapacity = value;
            foreach (var history in _history.Values)
                history.Resize(value);
        }
    }

    /// <summary>
    /// 포인트 목록을 바꾼다. 목록에서 빠진 포인트의 값과 이력은 지운다.
    /// </summary>
    public void SetPoints(IEnumerable<LivePointInfo> points)
    {
        var list = points.ToList();
        var duplicate = list.GroupBy(p => p.Id, StringComparer.Ordinal).FirstOrDefault(g => g.Count() > 1);
        if (duplicate != null)
            throw new ArgumentException($"duplicate point id '{duplicate.Key}'", nameof(points));

        if (list.SequenceEqual(_points))
            return;

        _points = list;
        var ids = list.Select(p => p.Id).ToHashSet(StringComparer.Ordinal);
        foreach (var removed in _latest.Keys.Where(k => !ids.Contains(k)).ToList())
        {
            _latest.Remove(removed);
            _history.Remove(removed);
        }
        PointsChanged?.Invoke(this, EventArgs.Empty);
    }

    public LivePointInfo? FindPoint(string? pointId)
        => pointId == null ? null : _points.FirstOrDefault(p => p.Id == pointId);

    public LiveValue? GetLatest(string pointId)
        => _latest.TryGetValue(pointId, out var value) ? value : null;

    public IReadOnlyList<LiveValue> GetHistory(string pointId)
        => _history.TryGetValue(pointId, out var history) ? history.ToArray() : [];

    public IDisposable Subscribe(string? pointId, Action<LivePointUpdate> onUpdate)
    {
        ArgumentNullException.ThrowIfNull(onUpdate);
        _context ??= SynchronizationContext.Current;

        var subscription = new Subscription(this, pointId, onUpdate);
        // 시작하면서 낸 값은 보통 알림으로 이미 받으므로, 시작 전부터 있던 값만 다시 보내 준다.
        var existing = _latest.ToList();
        _subscriptions.Add(subscription);
        if (_subscriptions.Count == 1)
            Run(_onStart, "start");

        foreach (var (id, value) in existing)
        {
            // 시작하면서 새 값으로 바뀐 포인트는 이미 새 값을 받았다. 옛 값을 뒤늦게 보내면 화면이 되돌아간다.
            if ((pointId == null || pointId == id)
                && _latest.TryGetValue(id, out var current) && ReferenceEquals(current, value))
                Deliver(subscription, new LivePointUpdate(id, value));
        }
        return subscription;
    }

    public void Publish(string pointId, LiveValue value)
        => Publish([new LivePointUpdate(pointId, value)]);

    /// <summary>
    /// 값들을 한꺼번에 반영한 뒤 알린다. 알림을 받은 구독자가 다른 포인트를 읽어도 같은 회차의 값이 보인다.
    /// 목록에 없는 포인트 id 는 무시한다.
    /// </summary>
    public void Publish(IReadOnlyList<LivePointUpdate> updates)
    {
        var context = _context;
        if (context != null && SynchronizationContext.Current != context)
        {
            var copy = updates.ToArray();
            context.Post(_ => PublishCore(copy), null);
            return;
        }
        PublishCore(updates);
    }

    /// <summary>
    /// 모든 포인트의 값과 이력을 지운다 (오래 멈췄다 다시 시작할 때 등).
    /// </summary>
    public void Clear()
    {
        _latest.Clear();
        _history.Clear();
    }

    /// <summary>
    /// 데이터소스가 삭제될 때. 구독을 모두 끊고 멈춘다.
    /// </summary>
    public void Shutdown()
    {
        var wasActive = IsActive;
        foreach (var subscription in _subscriptions)
            subscription.MarkDisposed();
        _subscriptions.Clear();
        if (wasActive)
            Run(_onStop, "stop");
    }

    private void PublishCore(IReadOnlyList<LivePointUpdate> updates)
    {
        var accepted = new List<LivePointUpdate>(updates.Count);
        foreach (var update in updates)
        {
            if (FindPoint(update.PointId) == null)
                continue;
            _latest[update.PointId] = update.Value;
            if (!_history.TryGetValue(update.PointId, out var history))
                _history[update.PointId] = history = new LiveHistory<LiveValue>(_historyCapacity);
            history.Add(update.Value);
            accepted.Add(update);
        }

        foreach (var subscription in _subscriptions.ToArray())
        {
            foreach (var update in accepted)
            {
                if (subscription.PointId == null || subscription.PointId == update.PointId)
                    Deliver(subscription, update);
            }
        }
    }

    private void Unsubscribe(Subscription subscription)
    {
        if (_subscriptions.Remove(subscription) && _subscriptions.Count == 0)
            Run(_onStop, "stop");
    }

    private static void Deliver(Subscription subscription, LivePointUpdate update)
    {
        if (subscription.IsDisposed)
            return;
        try
        {
            subscription.OnUpdate(update);
        }
        catch (Exception exception)
        {
            Debug.WriteLine($"[LiveDataHub] subscriber failed: {exception}");
        }
    }

    private static void Run(Action action, string what)
    {
        try
        {
            action();
        }
        catch (Exception exception)
        {
            Debug.WriteLine($"[LiveDataHub] {what} failed: {exception}");
        }
    }

    private sealed class Subscription(LiveDataHub owner, string? pointId, Action<LivePointUpdate> onUpdate) : IDisposable
    {
        public string? PointId { get; } = pointId;

        public Action<LivePointUpdate> OnUpdate { get; } = onUpdate;

        public bool IsDisposed { get; private set; }

        public void MarkDisposed() => IsDisposed = true;

        public void Dispose()
        {
            if (IsDisposed)
                return;
            IsDisposed = true;
            owner.Unsubscribe(this);
        }
    }
}
