using System.Collections.ObjectModel;

using CommunityToolkit.Mvvm.ComponentModel;

using Corathing.Contracts.Attributes;
using Corathing.Contracts.Bases;
using Corathing.Contracts.Services;
using Corathing.Widgets.Basics.DataSources.SystemMetrics;

using Microsoft.Extensions.DependencyInjection;

namespace Corathing.Widgets.Basics.Widgets.SystemMonitors;

public enum SystemMetricKind
{
    Cpu,
    Memory,
    Disk,
    Network,
}

/// <summary>
/// 위젯에 보이는 한 줄 (CPU, 메모리, 디스크, 네트워크 중 하나).
/// </summary>
public partial class SystemMetricRow : ObservableObject
{
    public SystemMetricRow(SystemMetricKind kind, string label)
    {
        Kind = kind;
        _label = label;
    }

    public SystemMetricKind Kind { get; }

    [ObservableProperty]
    private string _label;

    [ObservableProperty]
    private string _valueText = "-";

    [ObservableProperty]
    private string? _detailText;

    /// <summary>
    /// 막대로 그릴 비율 (0~100). 그래프가 없는 행에서 쓴다.
    /// </summary>
    [ObservableProperty]
    private double _percent;

    [ObservableProperty]
    private bool _hasGraph;

    [ObservableProperty]
    private IReadOnlyList<double>? _history;

    /// <summary>
    /// 두 번째 선 (네트워크 송신). 없으면 null.
    /// </summary>
    [ObservableProperty]
    private IReadOnlyList<double>? _secondaryHistory;

    /// <summary>
    /// 그래프 세로 최댓값. NaN 이면 자동.
    /// </summary>
    [ObservableProperty]
    private double _graphMaximum = double.NaN;

    [ObservableProperty]
    private int _graphCapacity;
}

[EntryCoraWidget(
    contextType: typeof(SystemMonitorWidgetContext),
    customSettingsType: typeof(SystemMonitorOption),
    customSettingsContextType: typeof(SystemMonitorOptionContext),
    name: "Create System Monitor",
    description: "Shows CPU, memory, disk and network usage of this PC.",
    menuPath: "Default/System Monitor",
    menuOrder: 0,
    defaultColumnSpan: 3,
    defaultRowSpan: 2,
    minimumColumnSpan: 2,
    minimumRowSpan: 1
    )]
[EntryCoraWidgetName(ApplicationLanguage.en_US, "System Monitor")]
[EntryCoraWidgetName(ApplicationLanguage.ko_KR, "시스템 리소스")]
[EntryCoraWidgetDescription(ApplicationLanguage.en_US, "Shows CPU, memory, disk and network usage of this PC")]
[EntryCoraWidgetDescription(ApplicationLanguage.ko_KR, "이 PC 의 CPU, 메모리, 디스크, 네트워크 사용량 표시")]
[EntryCoraWidgetDefaultTitle(ApplicationLanguage.en_US, "System")]
[EntryCoraWidgetDefaultTitle(ApplicationLanguage.ko_KR, "시스템")]
public partial class SystemMonitorWidgetContext : WidgetContext
{
    private SystemMonitorOption _option = new();
    private IDisposable? _subscription;
    private int _attachedViews;

    public ObservableCollection<SystemMetricRow> Rows { get; } = new();

    [ObservableProperty]
    private bool _showGraph = true;

    [ObservableProperty]
    private SystemMetricsDataSourceContext? _dataSource;

    public override void OnCreate(IServiceProvider services, WidgetState state)
    {
        BuildRows();
    }

    public override void OnStateChanged(WidgetState state)
    {
        if (state.CustomSettings is not SystemMonitorOption option)
            return;

        _option = option;
        ShowGraph = option.ShowGraph;
        BuildRows();

        var dataSourceService = _services?.GetRequiredService<IDataSourceService>();
        var dataSource = dataSourceService?.GetOrFirstOrCreateDataSourceContext<SystemMetricsDataSourceContext>(
            option.SystemMetricsDataSourceId);

        if (!ReferenceEquals(dataSource, DataSource))
        {
            Unsubscribe();
            DataSource = dataSource;
            if (_attachedViews > 0)
                Subscribe();
        }
        else if (DataSource?.Latest is { } latest)
        {
            // 옵션만 바뀌었으면 다음 측정을 기다리지 않고 바로 다시 그린다.
            Update(latest);
        }

        // 고른(또는 새로 만든) 데이터소스를 저장해 두어야 내보내기에서 @key 로 이어진다.
        if (IsTemporal == false && dataSource?.DataSourceId != null &&
            option.SystemMetricsDataSourceId != dataSource.DataSourceId)
        {
            option.SystemMetricsDataSourceId = dataSource.DataSourceId;
            _appStateService?.UpdateWidget(state);
        }
    }

    /// <summary>
    /// 뷰가 화면에 붙을 때 부른다. 보이는 뷰가 하나라도 있을 때만 데이터소스를 구독한다.
    /// (설정 창의 미리보기용 임시 위젯은 Destroy 되지 않으므로 OnCreate 에서 구독하면 측정이 멈추지 않는다.)
    /// </summary>
    public void Attach()
    {
        _attachedViews++;
        if (_attachedViews == 1)
            Subscribe();
    }

    public void Detach()
    {
        if (_attachedViews == 0)
            return;
        _attachedViews--;
        if (_attachedViews == 0)
            Unsubscribe();
    }

    public override void OnDestroy()
    {
        _attachedViews = 0;
        Unsubscribe();
    }

    private void Subscribe()
    {
        if (_subscription != null || DataSource == null)
            return;
        _subscription = DataSource.Subscribe(Update);
    }

    private void Unsubscribe()
    {
        _subscription?.Dispose();
        _subscription = null;
    }

    private void BuildRows()
    {
        var wanted = new List<SystemMetricKind>();
        if (_option.ShowCpu) wanted.Add(SystemMetricKind.Cpu);
        if (_option.ShowMemory) wanted.Add(SystemMetricKind.Memory);
        if (_option.ShowDisk) wanted.Add(SystemMetricKind.Disk);
        if (_option.ShowNetwork) wanted.Add(SystemMetricKind.Network);

        if (Rows.Select(r => r.Kind).SequenceEqual(wanted))
        {
            UpdateDiskLabel();
            return;
        }

        Rows.Clear();
        foreach (var kind in wanted)
        {
            Rows.Add(kind switch
            {
                SystemMetricKind.Cpu => new SystemMetricRow(kind, "CPU") { HasGraph = true, GraphMaximum = 100 },
                SystemMetricKind.Memory => new SystemMetricRow(kind, "RAM") { HasGraph = true, GraphMaximum = 100 },
                SystemMetricKind.Disk => new SystemMetricRow(kind, DiskLabel()),
                _ => new SystemMetricRow(kind, "NET") { HasGraph = true },
            });
        }
    }

    private string DiskLabel()
    {
        var name = SystemMetricsMath.NormalizeDriveName(_option.Drive ?? SystemMetricsDataSourceContext.SystemDriveName);
        return name?.TrimEnd('\\') ?? "Disk";
    }

    private void UpdateDiskLabel()
    {
        foreach (var row in Rows.Where(r => r.Kind == SystemMetricKind.Disk))
            row.Label = DiskLabel();
    }

    private void Update(SystemMetricsSnapshot snapshot)
    {
        var dataSource = DataSource;
        var capacity = dataSource?.HistoryLength ?? 0;

        foreach (var row in Rows)
        {
            row.GraphCapacity = capacity;
            switch (row.Kind)
            {
                case SystemMetricKind.Cpu:
                    row.ValueText = SystemMetricsMath.FormatPercent(snapshot.CpuPercent);
                    row.Percent = Percent(snapshot.CpuPercent);
                    row.History = dataSource?.CpuHistory.ToArray();
                    break;

                case SystemMetricKind.Memory:
                    row.ValueText = SystemMetricsMath.FormatPercent(snapshot.MemoryPercent);
                    row.DetailText = snapshot.MemoryTotalBytes > 0
                        ? $"{SystemMetricsMath.FormatBytes(snapshot.MemoryUsedBytes)} / {SystemMetricsMath.FormatBytes(snapshot.MemoryTotalBytes)}"
                        : null;
                    row.Percent = Percent(snapshot.MemoryPercent);
                    row.History = dataSource?.MemoryHistory.ToArray();
                    break;

                case SystemMetricKind.Disk:
                    var drive = snapshot.FindDrive(_option.Drive, SystemMetricsDataSourceContext.SystemDriveName);
                    if (drive == null)
                    {
                        row.ValueText = "-";
                        row.DetailText = "not found";
                        row.Percent = 0;
                    }
                    else
                    {
                        row.ValueText = SystemMetricsMath.FormatPercent(drive.UsedPercent);
                        row.DetailText = $"{SystemMetricsMath.FormatBytes(drive.FreeBytes)} free";
                        row.Percent = Percent(drive.UsedPercent);
                    }
                    break;

                case SystemMetricKind.Network:
                    row.ValueText = "↓ " + SystemMetricsMath.FormatRate(snapshot.NetworkReceiveBytesPerSecond);
                    row.DetailText = "↑ " + SystemMetricsMath.FormatRate(snapshot.NetworkSendBytesPerSecond);
                    var received = dataSource?.NetworkReceiveHistory.ToArray();
                    var sent = dataSource?.NetworkSendHistory.ToArray();
                    row.History = received;
                    row.SecondaryHistory = sent;
                    // 두 선을 같은 눈금으로 그린다.
                    row.GraphMaximum = Math.Max(1024, Math.Max(MaxOf(received), MaxOf(sent)));
                    break;
            }
        }
    }

    private static double Percent(double value) => double.IsNaN(value) ? 0 : Math.Clamp(value, 0, 100);

    private static double MaxOf(double[]? values)
    {
        if (values == null)
            return 0;
        var max = 0.0;
        foreach (var value in values)
        {
            if (!double.IsNaN(value) && value > max)
                max = value;
        }
        return max;
    }
}
