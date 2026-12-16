using Corathing.Contracts.Attributes;
using Corathing.Contracts.DataContexts;

namespace Corathing.Widgets.Basics.Widgets.TextInputs;

public class TextInputOption
{
    /// <summary>
    /// 글자를 받는 실시간 데이터소스 (예: Socket, Serial port 의 send, Variables 의 글자 변수).
    /// </summary>
    [ReferenceCoraDataSourceProperty(typeof(LiveDataSourceContext))]
    public Guid? DataSourceId { get; set; }

    /// <summary>
    /// 입력한 글자를 <c>value</c> 인자로 보낼 액션. 비우면 데이터소스에 <c>send</c> 가 있으면 그것, 없으면 <c>set</c>.
    /// </summary>
    public string? Action { get; set; }

    /// <summary>
    /// <c>point</c> 인자로 같이 보낼 포인트 (set 일 때). set 인데 비우면 쓸 수 있는 첫 글자 포인트.
    /// </summary>
    public string? Point { get; set; }

    public string? Label { get; set; }

    /// <summary>
    /// 기록에 보여줄 포인트. 비우면 <c>received</c>·<c>sent</c> 가 있으면 그 둘, 없으면 <see cref="Point"/>.
    /// </summary>
    public List<string> LogPoints { get; set; } = new();

    public bool ShowLog { get; set; } = true;

    public int MaxLines { get; set; } = 200;

    public bool ClearAfterSend { get; set; } = true;
}
