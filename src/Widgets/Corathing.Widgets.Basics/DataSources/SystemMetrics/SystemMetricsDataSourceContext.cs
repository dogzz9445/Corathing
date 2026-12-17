using System.Diagnostics;
using System.Windows.Threading;

using Corathing.Contracts.Attributes;
using Corathing.Contracts.Bases;
using Corathing.Contracts.DataContexts;
using Corathing.Contracts.Live;
using Corathing.Contracts.Services;

namespace Corathing.Widgets.Basics.DataSources.SystemMetrics;

/// <summary>
/// 이 PC 의 지표를 주기적으로 재서 포인트로 내놓는다. 구독하는 위젯이 있을 때만 잰다.
/// <para>
/// 포인트: <c>cpu</c>, <c>memory</c> (%), <c>memory.used</c>, <c>memory.total</c> (B),
/// <c>net.rx</c>, <c>net.tx</c> (B/s), 고정 드라이브마다 <c>disk.C</c> (%), <c>disk.C.free</c>, <c>disk.C.total</c> (B).
/// 액션: <c>refresh</c> (지금 한 번 재기).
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
public class SystemMetricsDataSourceContext : LiveDataSourceContext
{
    public const string Cpu = "cpu";
    public const string Memory = "memory";
    public const string MemoryUsed = "memory.used";
    public const string MemoryTotal = "memory.total";
    public const string NetworkReceive = "net.rx";
    public const string NetworkSend = "net.tx";

    private static readonly LivePointInfo[] FixedPoints =
    [
        new(Cpu, "CPU", Unit: "%", Minimum: 0, Maximum: 100),
        new(Memory, "Memory", Unit: "%", Minimum: 0, Maximum: 100),
        new(MemoryUsed, "Memory used", Unit: "B", Minimum: 0),
        new(MemoryTotal, "Memory total", Unit: "B", Minimum: 0),
        new(NetworkReceive, "Network receive", Unit: "B/s", Minimum: 0),
        new(NetworkSend, "Network send", Unit: "B/s", Minimum: 0),
    ];

    private static readonly LiveActionInfo[] SupportedActions =
    [
        new(LiveActions.Refresh, "Refresh", "Measure once now."),
    ];

    private readonly SystemMetricsSampler _sampler = new();
    private DispatcherTimer? _timer;
    private int _sampleIntervalMs = 1000;
    private string[] _driveNames = [];

    public SystemMetricsDataSourceContext()
    {
        Hub.SetPoints(FixedPoints);
    }

    public static string? SystemDriveName => SystemMetricsSampler.SystemDriveName;

    public override IReadOnlyList<LiveActionInfo> Actions => SupportedActions;

    public override void OnStateChanged(DataSourceState state)
    {
        var option = state.CustomSettigns as SystemMetricsDataSourceOption ?? new SystemMetricsDataSourceOption();

        _sampleIntervalMs = Math.Clamp(option.SampleIntervalMs,
            SystemMetricsDataSourceOption.MinimumSampleIntervalMs, SystemMetricsDataSourceOption.MaximumSampleIntervalMs);
        if (_timer != null)
            _timer.Interval = TimeSpan.FromMilliseconds(_sampleIntervalMs);

        Hub.HistoryCapacity = Math.Clamp(option.HistoryLength,
            SystemMetricsDataSourceOption.MinimumHistoryLength, SystemMetricsDataSourceOption.MaximumHistoryLength);
    }

    protected override void OnStartLive()
    {
        _timer ??= CreateTimer();
        _timer.Interval = TimeSpan.FromMilliseconds(_sampleIntervalMs);

        // 멈춰 있던 동안의 이력은 이어 붙이지 않는다.
        Hub.Clear();
        _sampler.Prime();
        _timer.Start();
    }

    protected override void OnStopLive()
    {
        _timer?.Stop();
    }

    protected override Task<LiveActionResult> OnInvokeAsync(
        LiveActionInfo action, IReadOnlyDictionary<string, string> arguments, CancellationToken cancellationToken)
    {
        if (!IsLive)
            _sampler.Prime();
        SampleNow();
        return Task.FromResult(LiveActionResult.Ok());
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

        UpdateDrivePoints(snapshot.Drives);

        var time = new DateTimeOffset(snapshot.Time);
        var updates = new List<LivePointUpdate>
        {
            Number(Cpu, snapshot.CpuPercent, time),
            Number(Memory, snapshot.MemoryPercent, time),
            Number(MemoryUsed, snapshot.MemoryTotalBytes > 0 ? snapshot.MemoryUsedBytes : double.NaN, time),
            Number(MemoryTotal, snapshot.MemoryTotalBytes > 0 ? snapshot.MemoryTotalBytes : double.NaN, time),
            Number(NetworkReceive, snapshot.NetworkReceiveBytesPerSecond, time),
            Number(NetworkSend, snapshot.NetworkSendBytesPerSecond, time),
        };
        foreach (var drive in snapshot.Drives)
        {
            var id = SystemMetricsMath.DrivePointId(drive.Name);
            updates.Add(Number(id, drive.UsedPercent, time));
            updates.Add(Number(id + ".free", drive.FreeBytes, time));
            updates.Add(Number(id + ".total", drive.TotalBytes, time));
        }
        Hub.Publish(updates);
    }

    private void UpdateDrivePoints(IReadOnlyList<DriveUsage> drives)
    {
        var names = drives.Select(d => d.Name).ToArray();
        if (names.SequenceEqual(_driveNames))
            return;
        _driveNames = names;

        var points = new List<LivePointInfo>(FixedPoints);
        foreach (var name in names)
        {
            var id = SystemMetricsMath.DrivePointId(name);
            var label = name.TrimEnd('\\');
            points.Add(new LivePointInfo(id, $"Disk {label}", Unit: "%", Minimum: 0, Maximum: 100));
            points.Add(new LivePointInfo(id + ".free", $"Disk {label} free", Unit: "B", Minimum: 0));
            points.Add(new LivePointInfo(id + ".total", $"Disk {label} total", Unit: "B", Minimum: 0));
        }
        Hub.SetPoints(points);
    }

    // 잴 수 없었던 값(NaN)은 오류 값으로 낸다.
    private static LivePointUpdate Number(string id, double value, DateTimeOffset time)
        => new(id, double.IsNaN(value) ? LiveValue.Failed("not available", time) : LiveValue.FromNumber(value, time));

    public override void OnDestroy()
    {
        base.OnDestroy();
        _timer?.Stop();
    }
}
