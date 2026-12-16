using Corathing.Contracts.Attributes;
using Corathing.Contracts.DataContexts;

namespace Corathing.Widgets.Basics.Widgets.Toggles;

public class ToggleOption
{
    /// <summary>
    /// 참거짓 포인트를 가진 실시간 데이터소스 (예: Variables).
    /// </summary>
    [ReferenceCoraDataSourceProperty(typeof(LiveDataSourceContext))]
    public Guid? DataSourceId { get; set; }

    /// <summary>
    /// 참거짓 포인트 id. 비우면 쓸 수 있는 첫 참거짓 포인트.
    /// 쓸 수 없는 포인트(예: Metric 의 ok)를 고르면 누를 수 없는 상태 표시등이 된다.
    /// </summary>
    public string? Point { get; set; }

    /// <summary>
    /// 위에 작게 쓰는 이름. 비우면 포인트 이름.
    /// </summary>
    public string? Label { get; set; }

    public string OnText { get; set; } = "ON";

    public string OffText { get; set; } = "OFF";
}
