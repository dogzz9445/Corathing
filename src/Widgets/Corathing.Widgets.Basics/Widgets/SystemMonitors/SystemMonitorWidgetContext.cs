using System.Collections.ObjectModel;

using CommunityToolkit.Mvvm.ComponentModel;

using Corathing.Contracts.Attributes;
using Corathing.Contracts.Bases;
using Corathing.Contracts.Live;
using Corathing.Contracts.Services;
using Corathing.Widgets.Basics.DataSources.SystemMetrics;
using Corathing.Widgets.Basics.Widgets.Lives;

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
public partial class SystemMonitorWidgetContext : LiveWidgetContext
{
    private SystemMonitorOption _option = new();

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
            DataSource = dataSource;
            Resubscribe();
        }
        else
        {
            // 옵션만 바뀌었으면 다음 측정을 기다리지 않고 바로 다시 그린다.
            UpdateAllRows();
        }

        // 고른(또는 새로 만든) 데이터소스를 저장해 두어야 내보내기에서 @key 로 이어진다.
        if (IsTemporal == false && dataSource?.DataSourceId != null &&
            option.SystemMetricsDataSourceId != dataSource.DataSourceId)
        {
            option.SystemMetricsDataSourceId = dataSource.DataSourceId;
            _appStateService?.UpdateWidget(state);
        }
    }

    protected override IDisposable? CreateSubscription()
        => DataSource?.Subscribe(null, OnPointUpdated);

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

    private string DrivePointId()
        => SystemMetricsMath.DrivePointId(_option.Drive ?? SystemMetricsDataSourceContext.SystemDriveName ?? "C");

    // 한 회차의 값은 모두 반영된 뒤 알림이 오므로, 행마다 대표 포인트 하나에만 반응한다.
    private void OnPointUpdated(LivePointUpdate update)
    {
        foreach (var row in Rows)
        {
            var primary = row.Kind switch
            {
                SystemMetricKind.Cpu => SystemMetricsDataSourceContext.Cpu,
                SystemMetricKind.Memory => SystemMetricsDataSourceContext.Memory,
                SystemMetricKind.Disk => DrivePointId(),
                _ => SystemMetricsDataSourceContext.NetworkReceive,
            };
            if (primary == update.PointId)
                UpdateRow(row);
        }
    }

    private void UpdateAllRows()
    {
        foreach (var row in Rows)
            UpdateRow(row);
    }

    private void UpdateRow(SystemMetricRow row)
    {
        var dataSource = DataSource;
        if (dataSource == null)
            return;
        row.GraphCapacity = dataSource.HistoryCapacity;

        switch (row.Kind)
        {
            case SystemMetricKind.Cpu:
            {
                var cpu = dataSource.GetLatest(SystemMetricsDataSourceContext.Cpu);
                row.ValueText = LiveValueFormatter.Format(cpu, "%");
                row.Percent = Percent(cpu);
                row.History = dataSource.GetNumberHistory(SystemMetricsDataSourceContext.Cpu);
                break;
            }

            case SystemMetricKind.Memory:
            {
                var memory = dataSource.GetLatest(SystemMetricsDataSourceContext.Memory);
                var used = dataSource.GetLatest(SystemMetricsDataSourceContext.MemoryUsed);
                var total = dataSource.GetLatest(SystemMetricsDataSourceContext.MemoryTotal);
                row.ValueText = LiveValueFormatter.Format(memory, "%");
                row.DetailText = used?.Number != null && total?.Number != null
                    ? $"{LiveValueFormatter.Format(used, "B")} / {LiveValueFormatter.Format(total, "B")}"
                    : null;
                row.Percent = Percent(memory);
                row.History = dataSource.GetNumberHistory(SystemMetricsDataSourceContext.Memory);
                break;
            }

            case SystemMetricKind.Disk:
            {
                var id = DrivePointId();
                var usage = dataSource.GetLatest(id);
                if (usage == null)
                {
                    row.ValueText = "-";
                    row.DetailText = "not found";
                    row.Percent = 0;
                }
                else
                {
                    row.ValueText = LiveValueFormatter.Format(usage, "%");
                    var free = dataSource.GetLatest(id + ".free");
                    row.DetailText = free?.Number != null ? $"{LiveValueFormatter.Format(free, "B")} free" : null;
                    row.Percent = Percent(usage);
                }
                break;
            }

            case SystemMetricKind.Network:
            {
                row.ValueText = "↓ " + LiveValueFormatter.Format(dataSource.GetLatest(SystemMetricsDataSourceContext.NetworkReceive), "B/s");
                row.DetailText = "↑ " + LiveValueFormatter.Format(dataSource.GetLatest(SystemMetricsDataSourceContext.NetworkSend), "B/s");
                var received = dataSource.GetNumberHistory(SystemMetricsDataSourceContext.NetworkReceive);
                var sent = dataSource.GetNumberHistory(SystemMetricsDataSourceContext.NetworkSend);
                row.History = received;
                row.SecondaryHistory = sent;
                // 두 선을 같은 눈금으로 그린다.
                row.GraphMaximum = Math.Max(1024, Math.Max(MaxOf(received), MaxOf(sent)));
                break;
            }
        }
    }

    private static double Percent(LiveValue? value)
        => value?.Number is { } number && !double.IsNaN(number) ? Math.Clamp(number, 0, 100) : 0;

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
