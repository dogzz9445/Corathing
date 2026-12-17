using Corathing.Contracts.Attributes;
using Corathing.Contracts.DataContexts;

namespace Corathing.Widgets.Basics.Widgets.ValueTiles;

public class ValueTileOption
{
    /// <summary>
    /// 값을 읽을 데이터소스. 실시간 데이터소스면 종류는 상관없다 (System Metrics, Metric …).
    /// </summary>
    [ReferenceCoraDataSourceProperty(typeof(LiveDataSourceContext))]
    public Guid? DataSourceId { get; set; }

    /// <summary>
    /// 포인트 id (예: "cpu", "value", "disk.C.free"). 비우면 데이터소스의 첫 포인트.
    /// </summary>
    public string? Point { get; set; }

    /// <summary>
    /// 위에 작게 쓰는 이름. 비우면 포인트 이름.
    /// </summary>
    public string? Label { get; set; }

    /// <summary>
    /// 단위. 비우면 포인트의 단위.
    /// </summary>
    public string? Unit { get; set; }

    /// <summary>
    /// 소수 자릿수. 비우면 자동.
    /// </summary>
    public int? Decimals { get; set; }

    /// <summary>
    /// 이 값을 넘으면(AlertWhenBelow 면 밑돌면) 경고 색.
    /// </summary>
    public double? WarningAt { get; set; }

    /// <summary>
    /// 이 값을 넘으면(AlertWhenBelow 면 밑돌면) 위험 색.
    /// </summary>
    public double? CriticalAt { get; set; }

    /// <summary>
    /// 값이 작을수록 나쁜 경우 (예: 남은 디스크).
    /// </summary>
    public bool AlertWhenBelow { get; set; }

    public bool ShowGraph { get; set; } = true;
}
