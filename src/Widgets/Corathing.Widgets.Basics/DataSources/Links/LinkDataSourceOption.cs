namespace Corathing.Widgets.Basics.DataSources.Links;

/// <summary>
/// 바이트 스트림으로 장치·서버와 주고받는 데이터소스(소켓, 시리얼)의 공통 옵션.
/// </summary>
public abstract class LinkDataSourceOption
{
    /// <summary>
    /// Text: UTF-8 글자. Hex: "01 A0 FF" 같은 16진수 바이트.
    /// </summary>
    public LinkPayloadFormat Format { get; set; } = LinkPayloadFormat.Text;

    /// <summary>
    /// Text 형식에서 보낼 때 끝에 붙이고, 받을 때 메시지를 나누는 줄 끝.
    /// None 이거나 Hex 형식이면 받은 덩어리 그대로 한 메시지 (UDP 는 데이터그램 하나가 한 메시지).
    /// </summary>
    public LinkLineEnding LineEnding { get; set; } = LinkLineEnding.Lf;

    /// <summary>
    /// 구독하는 위젯이 있는 동안 연결해 둔다. 끄면 토글(<c>connected</c>)이나 send 때만 연결.
    /// </summary>
    public bool AutoConnect { get; set; } = true;

    /// <summary>
    /// 연결이 끊기면 이 시간 뒤 다시 연결. 0 이면 다시 연결하지 않음. 사용자가 끊은 경우는 다시 연결하지 않는다.
    /// </summary>
    public int ReconnectSeconds { get; set; } = 5;

    public int ConnectTimeoutSeconds { get; set; } = 5;

    /// <summary>
    /// <c>received</c> 와 장치 포인트의 이력 길이.
    /// </summary>
    public int HistoryLength { get; set; } = 50;

    /// <summary>
    /// 장치 명령을 포인트로 (Text 형식에서만). 토글·슬라이더·값 타일이 그대로 붙는다.
    /// </summary>
    public List<DevicePointDefinition> Points { get; set; } = new();

    /// <summary>
    /// 연결된 동안 장치 포인트의 query 를 이 주기로 보낸다. 0 이면 연결 직후와 set 직후에만.
    /// </summary>
    public int PollSeconds { get; set; }
}
