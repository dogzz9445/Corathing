using Corathing.Contracts.Attributes;
using Corathing.Contracts.DataContexts;

namespace Corathing.Widgets.Basics.Widgets.ActionButtons;

public class ActionButtonOption
{
    /// <summary>
    /// 일을 시킬 데이터소스. 실시간 데이터소스면 종류는 상관없다.
    /// </summary>
    [ReferenceCoraDataSourceProperty(typeof(LiveDataSourceContext))]
    public Guid? DataSourceId { get; set; }

    /// <summary>
    /// 액션 id (예: "refresh"). 비우면 데이터소스의 첫 액션.
    /// </summary>
    public string? Action { get; set; }

    /// <summary>
    /// 버튼 글자. 비우면 액션 이름.
    /// </summary>
    public string? Label { get; set; }

    /// <summary>
    /// 액션에 넘길 인자.
    /// </summary>
    public Dictionary<string, string>? Arguments { get; set; }
}
