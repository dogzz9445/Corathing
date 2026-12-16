using Corathing.Widgets.Basics.DataSources.Links;

namespace Corathing.Widgets.Basics.DataSources.SerialPorts;

// System.IO.Ports 의 열거형을 옵션에 쓰지 않는다: 옵션은 카탈로그·매니페스트에 그대로 나가는 POCO 다.

public enum SerialParity
{
    None,
    Odd,
    Even,
    Mark,
    Space,
}

public enum SerialStopBits
{
    One,
    OnePointFive,
    Two,
}

public enum SerialHandshake
{
    None,
    XOnXOff,
    RequestToSend,
    RequestToSendXOnXOff,
}

public class SerialPortDataSourceOption : LinkDataSourceOption
{
    /// <summary>
    /// 포트 이름 (예: COM3).
    /// </summary>
    public string? PortName { get; set; }

    public int BaudRate { get; set; } = 9_600;

    /// <summary>
    /// 5–8.
    /// </summary>
    public int DataBits { get; set; } = 8;

    public SerialParity Parity { get; set; } = SerialParity.None;

    public SerialStopBits StopBits { get; set; } = SerialStopBits.One;

    public SerialHandshake Handshake { get; set; } = SerialHandshake.None;

    /// <summary>
    /// 연결하는 동안 DTR 을 켠다. 일부 보드(아두이노 등)는 DTR 이 켜질 때 재시작한다.
    /// </summary>
    public bool DtrEnable { get; set; }

    public bool RtsEnable { get; set; }
}
