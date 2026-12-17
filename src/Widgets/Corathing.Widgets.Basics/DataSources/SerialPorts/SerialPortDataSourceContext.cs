using System.Globalization;
using System.IO;
using System.IO.Ports;

using Corathing.Contracts.Attributes;
using Corathing.Contracts.Services;
using Corathing.Widgets.Basics.DataSources.Links;

namespace Corathing.Widgets.Basics.DataSources.SerialPorts;

/// <summary>
/// 시리얼(COM) 포트로 장치와 메시지를 주고받는다. 포인트·액션은 <see cref="LinkDataSourceContext{TOption}"/> 와 같다:
/// <c>connected</c>, <c>received</c>, <c>sent</c>, <c>status</c> + 장치 포인트 / <c>send</c>, <c>set</c>, <c>toggle</c>, <c>refresh</c>.
/// </summary>
[EntryCoraDataSource(
    dataSourceType: typeof(SerialPortDataSourceContext),
    optionType: typeof(SerialPortDataSourceOption),
    settingsContextType: typeof(SerialPortDataSourceOptionContext),
    name: "Serial port",
    description: "Talks to a device over a serial (COM) port.",
    defaultTitle: "Serial port"
)]
[EntryCoraDataSourceDefaultTitle(ApplicationLanguage.en_US, "Serial port")]
[EntryCoraDataSourceDefaultTitle(ApplicationLanguage.ko_KR, "시리얼 포트")]
[EntryCoraDataSourceName(ApplicationLanguage.en_US, "Serial port")]
[EntryCoraDataSourceName(ApplicationLanguage.ko_KR, "시리얼 포트")]
[EntryCoraDataSourceDescription(ApplicationLanguage.en_US, "Talks to a device over a serial (COM) port.")]
[EntryCoraDataSourceDescription(ApplicationLanguage.ko_KR, "시리얼(COM) 포트로 장치와 메시지를 주고받습니다.")]
public class SerialPortDataSourceContext : LinkDataSourceContext<SerialPortDataSourceOption>
{
    protected override string? Validate(SerialPortDataSourceOption option)
    {
        if (string.IsNullOrWhiteSpace(option.PortName))
            return "set the port name (e.g. COM3)";
        if (option.BaudRate <= 0)
            return "set the baud rate";
        if (option.DataBits is < 5 or > 8)
            return "data bits must be 5–8";
        return null;
    }

    protected override string Describe(SerialPortDataSourceOption option)
        => $"{option.PortName?.Trim()} {option.BaudRate.ToString(CultureInfo.InvariantCulture)} "
            + $"{option.DataBits.ToString(CultureInfo.InvariantCulture)}{option.Parity.ToString()[0]}{StopBitsText(option.StopBits)}";

    protected override string ConnectionKey(SerialPortDataSourceOption option)
        => $"{Describe(option)}|{option.Handshake}|{option.DtrEnable}|{option.RtsEnable}";

    protected override Task<ILinkConnection> OpenAsync(SerialPortDataSourceOption option, CancellationToken cancellationToken)
    {
        // SerialPort.Open 은 동기이고 잠깐 막힐 수 있어 스레드 풀에서 연다.
        return Task.Run<ILinkConnection>(() =>
        {
            cancellationToken.ThrowIfCancellationRequested();
            var port = new SerialPort(option.PortName!.Trim(), option.BaudRate, ToParity(option.Parity),
                option.DataBits, ToStopBits(option.StopBits))
            {
                Handshake = ToHandshake(option.Handshake),
                DtrEnable = option.DtrEnable,
                RtsEnable = option.RtsEnable,
                ReadTimeout = SerialPort.InfiniteTimeout,
                WriteTimeout = 5_000,
            };
            try
            {
                port.Open();
                return new SerialConnection(port);
            }
            catch
            {
                port.Dispose();
                throw;
            }
        }, cancellationToken);
    }

    /// <summary>
    /// 이 PC 의 시리얼 포트 이름. 설정 화면의 목록.
    /// </summary>
    public static string[] GetPortNames()
    {
        try
        {
            return SerialPort.GetPortNames().Distinct(StringComparer.OrdinalIgnoreCase).Order(StringComparer.OrdinalIgnoreCase).ToArray();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or PlatformNotSupportedException)
        {
            return [];
        }
    }

    private static string StopBitsText(SerialStopBits stopBits) => stopBits switch
    {
        SerialStopBits.OnePointFive => "1.5",
        SerialStopBits.Two => "2",
        _ => "1",
    };

    private static Parity ToParity(SerialParity parity) => parity switch
    {
        SerialParity.Odd => Parity.Odd,
        SerialParity.Even => Parity.Even,
        SerialParity.Mark => Parity.Mark,
        SerialParity.Space => Parity.Space,
        _ => Parity.None,
    };

    private static StopBits ToStopBits(SerialStopBits stopBits) => stopBits switch
    {
        SerialStopBits.OnePointFive => StopBits.OnePointFive,
        SerialStopBits.Two => StopBits.Two,
        _ => StopBits.One,
    };

    private static Handshake ToHandshake(SerialHandshake handshake) => handshake switch
    {
        SerialHandshake.XOnXOff => Handshake.XOnXOff,
        SerialHandshake.RequestToSend => Handshake.RequestToSend,
        SerialHandshake.RequestToSendXOnXOff => Handshake.RequestToSendXOnXOff,
        _ => Handshake.None,
    };

    private sealed class SerialConnection(SerialPort port) : ILinkConnection
    {
        private readonly Stream _stream = port.BaseStream;
        private readonly CancellationTokenSource _closed = new();
        private readonly byte[] _buffer = new byte[4 * 1024];

        public async Task SendAsync(byte[] bytes, CancellationToken cancellationToken)
        {
            await _stream.WriteAsync(bytes, cancellationToken);
            await _stream.FlushAsync(cancellationToken);
        }

        public async Task<byte[]?> ReceiveAsync()
        {
            // 시리얼 스트림은 취소 토큰을 잘 따르지 않는다. Dispose 로 포트를 닫으면 읽기가 예외로 끝난다.
            var read = await _stream.ReadAsync(_buffer, _closed.Token);
            return read == 0 ? null : _buffer.AsSpan(0, read).ToArray();
        }

        public void Dispose()
        {
            _closed.Cancel();
            try
            {
                port.Close();
            }
            catch (IOException)
            {
                // 장치를 뽑은 뒤 닫으면 실패할 수 있다. 이미 끊긴 것이므로 무시.
            }
            port.Dispose();
        }
    }
}
