using Corathing.Widgets.Basics.DataSources.Links;

namespace Corathing.Widgets.Basics.DataSources.Sockets;

public enum SocketProtocol
{
    Tcp,
    Udp,
}

public class SocketDataSourceOption : LinkDataSourceOption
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
}
