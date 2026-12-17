using Corathing.Contracts.Attributes;
using Corathing.Contracts.DataContexts;

namespace Corathing.Widgets.Basics.Widgets.Sliders;

public class SliderOption
{
    /// <summary>
    /// 숫자 포인트를 <c>set</c> 으로 바꿀 수 있는 실시간 데이터소스 (예: Variables).
    /// </summary>
    [ReferenceCoraDataSourceProperty(typeof(LiveDataSourceContext))]
    public Guid? DataSourceId { get; set; }

    /// <summary>
    /// 숫자 포인트 id. 비우면 쓸 수 있는 첫 숫자 포인트.
    /// </summary>
    public string? Point { get; set; }

    /// <summary>
    /// 위에 작게 쓰는 이름. 비우면 포인트 이름.
    /// </summary>
    public string? Label { get; set; }

    /// <summary>
    /// 범위. 비우면 포인트의 범위, 그것도 없으면 0..100.
    /// </summary>
    public double? Minimum { get; set; }

    public double? Maximum { get; set; }

    /// <summary>
    /// 한 칸의 크기. 보내는 값은 이 단위로 맞춘다. 0 이하면 맞추지 않는다.
    /// </summary>
    public double Step { get; set; } = 1;

    /// <summary>
    /// 표시할 소수 자릿수. 비우면 자동.
    /// </summary>
    public int? Decimals { get; set; }
}
