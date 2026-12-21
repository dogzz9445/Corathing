using Corathing.Contracts.Attributes;
using Corathing.Contracts.DataContexts;

namespace Corathing.Widgets.Basics.Widgets.ItemLists;

public class ItemListOption
{
    /// <summary>
    /// 다른 곳(데이터소스 관리 화면 등)에서 이 위젯을 만들어 달라고 할 때 쓰는 타입 이름.
    /// </summary>
    public const string WidgetContextTypeName = "Corathing.Widgets.Basics.Widgets.ItemLists.ItemListWidgetContext";

    /// <summary>
    /// 항목 목록을 내는 실시간 데이터소스 (예: NetworkProfiles).
    /// </summary>
    [ReferenceCoraDataSourceProperty(typeof(LiveDataSourceContext))]
    public Guid? DataSourceId { get; set; }

    /// <summary>
    /// 컬렉션 id. 비우면 데이터소스의 첫 컬렉션.
    /// </summary>
    public string? Collection { get; set; }

    /// <summary>
    /// 항목의 실행 버튼이 부르는 액션 id. 비우면 컬렉션의 첫 항목 액션(보통 apply).
    /// </summary>
    public string? ItemAction { get; set; }

    /// <summary>
    /// 위젯에서 항목을 추가·수정·복사·삭제할 수 있다 (데이터소스가 지원할 때).
    /// </summary>
    public bool AllowEdit { get; set; } = true;
}
