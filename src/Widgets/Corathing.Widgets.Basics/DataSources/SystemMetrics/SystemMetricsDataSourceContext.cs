using System.Diagnostics;
using System.Windows.Threading;

using Corathing.Contracts.Attributes;
using Corathing.Contracts.Bases;
using Corathing.Contracts.DataContexts;
using Corathing.Contracts.Services;

namespace Corathing.Widgets.Basics.DataSources.SystemMetrics;

/// <summary>
/// 시스템 지표를 주기적으로 재서 구독한 위젯들에게 나눠 준다. 위젯이 여럿이어도 측정은 한 번.
/// <para>
/// 구독자가 있을 때만 측정한다 (첫 구독에 시작, 마지막 구독 해제에 멈춤). 구독과 알림은 UI 스레드에서 일어난다.
/// </para>
/// </summary>
[EntryCoraDataSource(
    dataSourceType: typeof(SystemMetricsDataSourceContext),
    optionType: typeof(SystemMetricsDataSourceOption),
    settingsContextType: typeof(SystemMetricsDataSourceOptionContext),
    name: "System Metrics",
    description: "Samples CPU, memory, disk and network usage of this PC.",
    defaultTitle: "This PC"
)]
[EntryCoraDataSourceDefaultTitle(ApplicationLanguage.en_US, "This PC")]
[EntryCoraDataSourceDefaultTitle(ApplicationLanguage.ko_KR, "내 PC")]
[EntryCoraDataSourceName(ApplicationLanguage.en_US, "System Metrics")]
[EntryCoraDataSourceName(ApplicationLanguage.ko_KR, "시스템 지표")]
[EntryCoraDataSourceDescription(ApplicationLanguage.en_US, "Samples CPU, memory, disk and network usage of this PC.")]
[EntryCoraDataSourceDescription(ApplicationLanguage.ko_KR, "이 PC 의 CPU, 메모리, 디스크, 네트워크 사용량을 잽니다.")]
public class SystemMetricsDataSourceContext : DataSourceContext
{
    private readonly SystemMetricsSampler _sampler = new();
    private readonly List<Action<SystemMetricsSnapshot>> _subscribers = new();
    private DispatcherTimer? _timer;
    private int _sampleIntervalMs = 1000;

    public MetricHistory CpuHistory { get; } = new(60);
    public MetricHistory MemoryHistory { get; } = new(60);
    public MetricHistory NetworkReceiveHistory { get; } = new(60);
    public MetricHistory NetworkSendHistory { get; } = new(60);

    /// <summary>
    /// 가장 최근 측정값. 아직 측정 전이면 null.
    /// </summary>
    public SystemMetricsSnapshot? Latest { get; private set; }

    public int HistoryLength => CpuHistory.Capacity;

    public bool IsSampling => _timer?.IsEnabled == true;

    public static string? SystemDriveName => SystemMetricsSampler.SystemDriveName;

    public override void OnStateChanged(DataSourceState state)
    {
        var option = state.CustomSettigns as SystemMetricsDataSourceOption ?? new SystemMetricsDataSourceOption();

        _sampleIntervalMs = Math.Clamp(option.SampleIntervalMs,
            SystemMetricsDataSourceOption.MinimumSampleIntervalMs, SystemMetricsDataSourceOption.MaximumSampleIntervalMs);
        if (_timer != null)
            _timer.Interval = TimeSpan.FromMilliseconds(_sampleIntervalMs);

        var historyLength = Math.Clamp(option.HistoryLength,
            SystemMetricsDataSourceOption.MinimumHistoryLength, SystemMetricsDataSourceOption.MaximumHistoryLength);
        CpuHistory.Resize(historyLength);
        MemoryHistory.Resize(historyLength);
        NetworkReceiveHistory.Resize(historyLength);
        NetworkSendHistory.Resize(historyLength);
    }

    /// <summary>
    /// 측정할 때마다 <paramref name="onSample"/> 를 부른다. 이미 측정값이 있으면 바로 한 번 부른다.
    /// 돌려받은 객체를 Dispose 하면 구독이 끝난다.
    /// </summary>
    public IDisposable Subscribe(Action<SystemMetricsSnapshot> onSample)
    {
        ArgumentNullException.ThrowIfNull(onSample);

        _subscribers.Add(onSample);
        if (_subscribers.Count == 1)
            Start();
        else if (Latest != null)
            onSample(Latest);

        return new Subscription(this, onSample);
    }

    public override void OnDestroy()
    {
        _subscribers.Clear();
        Stop();
    }

    private void Unsubscribe(Action<SystemMetricsSnapshot> onSample)
    {
        if (_subscribers.Remove(onSample) && _subscribers.Count == 0)
            Stop();
    }

    private void Start()
    {
        _timer ??= CreateTimer();
        _timer.Interval = TimeSpan.FromMilliseconds(_sampleIntervalMs);

        // 멈춰 있던 동안의 이력은 이어 붙이지 않는다.
        CpuHistory.Clear();
        MemoryHistory.Clear();
        NetworkReceiveHistory.Clear();
        NetworkSendHistory.Clear();
        Latest = null;

        _sampler.Prime();
        _timer.Start();
    }

    private void Stop()
    {
        _timer?.Stop();
    }

    private DispatcherTimer CreateTimer()
    {
        var timer = new DispatcherTimer(DispatcherPriority.Background);
        timer.Tick += (_, _) => SampleNow();
        return timer;
    }

    private void SampleNow()
    {
        SystemMetricsSnapshot snapshot;
        try
        {
            snapshot = _sampler.Sample();
        }
        catch (Exception exception)
        {
            Debug.WriteLine($"[SystemMetrics] sample failed: {exception}");
            return;
        }

        CpuHistory.Add(snapshot.CpuPercent);
        MemoryHistory.Add(snapshot.MemoryPercent);
        NetworkReceiveHistory.Add(snapshot.NetworkReceiveBytesPerSecond);
        NetworkSendHistory.Add(snapshot.NetworkSendBytesPerSecond);
        Latest = snapshot;

        // 알림 중에 구독이 바뀌어도 되도록 복사본으로 돈다.
        foreach (var subscriber in _subscribers.ToArray())
        {
            try
            {
                subscriber(snapshot);
            }
            catch (Exception exception)
            {
                Debug.WriteLine($"[SystemMetrics] subscriber failed: {exception}");
            }
        }
    }

    private sealed class Subscription(SystemMetricsDataSourceContext owner, Action<SystemMetricsSnapshot> onSample) : IDisposable
    {
        private bool _disposed;

        public void Dispose()
        {
            if (_disposed)
                return;
            _disposed = true;
            owner.Unsubscribe(onSample);
        }
    }
}
