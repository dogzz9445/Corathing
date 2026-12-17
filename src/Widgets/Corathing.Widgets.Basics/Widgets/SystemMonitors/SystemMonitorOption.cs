using Corathing.Contracts.Attributes;
using Corathing.Widgets.Basics.DataSources.SystemMetrics;

namespace Corathing.Widgets.Basics.Widgets.SystemMonitors;

public class SystemMonitorOption
{
    public bool ShowCpu { get; set; } = true;
    public bool ShowMemory { get; set; } = true;
    public bool ShowDisk { get; set; } = true;
    public bool ShowNetwork { get; set; } = true;

    /// <summary>
    /// 그래프(최근 추이)를 그릴지.
    /// </summary>
    public bool ShowGraph { get; set; } = true;

    /// <summary>
    /// 디스크 행에 보여줄 드라이브 ("C", "D:\" 등). 비우면 시스템 드라이브.
    /// </summary>
    public string? Drive { get; set; }

    [ReferenceCoraDataSourceProperty(typeof(SystemMetricsDataSourceContext))]
    public Guid? SystemMetricsDataSourceId { get; set; }
}
