namespace Corathing.Widgets.Basics.DataSources.Sockets;

public class SocketDataSourceOption
{
    public const int MinimumPort = 1;
    public const int MaximumPort = 65_535;

    public SocketProtocol Protocol { get; set; } = SocketProtocol.Tcp;

    /// <summary>
    /// 상대 주소 (호스트 이름 또는 IP).
    /// </summary>
    public string? Host { get; set; }

    public int Port { get; set; }

    /// <summary>
    /// UDP 에서 받을 내 포트. 0 이면 아무 포트 (상대가 보낸 곳으로 답하는 장치만 받음).
    /// </summary>
    public int LocalPort { get; set; }

    /// <summary>
    /// Text: UTF-8 글자. Hex: "01 A0 FF" 같은 16진수 바이트.
    /// </summary>
    public SocketPayloadFormat Format { get; set; } = SocketPayloadFormat.Text;

    /// <summary>
    /// Text 형식에서 보낼 때 끝에 붙이고, TCP 로 받을 때 메시지를 나누는 줄 끝. None 이거나 Hex 형식이면 받은 덩어리 그대로 한 메시지.
    /// </summary>
    public SocketLineEnding LineEnding { get; set; } = SocketLineEnding.Lf;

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
    /// <c>received</c> 포인트 이력 길이.
    /// </summary>
    public int HistoryLength { get; set; } = 50;
}
