using System.Globalization;
using System.Net;
using System.Net.Sockets;

using Corathing.Contracts.Attributes;
using Corathing.Contracts.Services;
using Corathing.Widgets.Basics.DataSources.Links;

namespace Corathing.Widgets.Basics.DataSources.Sockets;

// Windows/WPF 에 의존하지 않는다 (테스트 프로젝트가 이 파일을 링크해서 루프백으로 검증).

/// <summary>
/// TCP 또는 UDP 로 장치·서버에 붙어서 메시지를 보내고, 받은 메시지를 포인트로 내놓는다.
/// 포인트·액션은 <see cref="LinkDataSourceContext{TOption}"/> 와 같다:
/// <c>connected</c>, <c>received</c>, <c>sent</c>, <c>status</c> + 장치 포인트 / <c>send</c>, <c>set</c>, <c>toggle</c>, <c>refresh</c>.
/// </summary>
[EntryCoraDataSource(
    dataSourceType: typeof(SocketDataSourceContext),
    optionType: typeof(SocketDataSourceOption),
    settingsContextType: typeof(SocketDataSourceOptionContext),
    name: "Socket",
    description: "Talks to a device or server over TCP or UDP.",
    defaultTitle: "Socket"
)]
[EntryCoraDataSourceDefaultTitle(ApplicationLanguage.en_US, "Socket")]
[EntryCoraDataSourceDefaultTitle(ApplicationLanguage.ko_KR, "소켓")]
[EntryCoraDataSourceName(ApplicationLanguage.en_US, "Socket")]
[EntryCoraDataSourceName(ApplicationLanguage.ko_KR, "소켓")]
[EntryCoraDataSourceDescription(ApplicationLanguage.en_US, "Talks to a device or server over TCP or UDP.")]
[EntryCoraDataSourceDescription(ApplicationLanguage.ko_KR, "TCP 또는 UDP 로 장치·서버와 메시지를 주고받습니다.")]
public class SocketDataSourceContext : LinkDataSourceContext<SocketDataSourceOption>
{
    protected override string? Validate(SocketDataSourceOption option)
        => string.IsNullOrWhiteSpace(option.Host)
            || option.Port is < SocketDataSourceOption.MinimumPort or > SocketDataSourceOption.MaximumPort
            ? "set host and port" : null;

    protected override string Describe(SocketDataSourceOption option)
        => $"{option.Protocol.ToString().ToLowerInvariant()}://{option.Host}:{option.Port.ToString(CultureInfo.InvariantCulture)}";

    protected override string ConnectionKey(SocketDataSourceOption option)
        => $"{Describe(option)}|{option.LocalPort.ToString(CultureInfo.InvariantCulture)}";

    protected override bool IsStream(SocketDataSourceOption option) => option.Protocol == SocketProtocol.Tcp;

    protected override async Task<ILinkConnection> OpenAsync(SocketDataSourceOption option, CancellationToken cancellationToken)
    {
        if (option.Protocol == SocketProtocol.Udp)
        {
            var udp = new UdpClient(Math.Clamp(option.LocalPort, 0, SocketDataSourceOption.MaximumPort));
            try
            {
                // Windows 는 상대 포트가 닫혀 있다는 ICMP 를 받으면 다음 수신을 실패시킨다. 장치가 늦게 켜져도 끊기지 않게 끈다.
                if (OperatingSystem.IsWindows())
                    udp.Client.IOControl(SioUdpConnReset, [0, 0, 0, 0], null);
                var addresses = await Dns.GetHostAddressesAsync(option.Host!, cancellationToken);
                var address = addresses.FirstOrDefault(a => a.AddressFamily == AddressFamily.InterNetwork) ?? addresses.First();
                udp.Connect(address, option.Port);
                return new UdpConnection(udp);
            }
            catch
            {
                udp.Dispose();
                throw;
            }
        }

        var tcp = new TcpClient { NoDelay = true };
        try
        {
            await tcp.ConnectAsync(option.Host!, option.Port, cancellationToken);
            return new TcpConnection(tcp);
        }
        catch
        {
            tcp.Dispose();
            throw;
        }
    }

    private const int SioUdpConnReset = -1744830452;

    private sealed class TcpConnection(TcpClient tcp) : ILinkConnection
    {
        private readonly NetworkStream _stream = tcp.GetStream();
        private readonly CancellationTokenSource _closed = new();
        private readonly byte[] _buffer = new byte[8 * 1024];

        public async Task SendAsync(byte[] bytes, CancellationToken cancellationToken)
            => await _stream.WriteAsync(bytes, cancellationToken);

        public async Task<byte[]?> ReceiveAsync()
        {
            var read = await _stream.ReadAsync(_buffer, _closed.Token);
            return read == 0 ? null : _buffer.AsSpan(0, read).ToArray();
        }

        public void Dispose()
        {
            _closed.Cancel();
            _stream.Dispose();
            tcp.Dispose();
        }
    }

    private sealed class UdpConnection(UdpClient udp) : ILinkConnection
    {
        private readonly CancellationTokenSource _closed = new();

        public async Task SendAsync(byte[] bytes, CancellationToken cancellationToken)
            => await udp.SendAsync(bytes, cancellationToken);

        public async Task<byte[]?> ReceiveAsync() => (await udp.ReceiveAsync(_closed.Token)).Buffer;

        public void Dispose()
        {
            _closed.Cancel();
            udp.Dispose();
        }
    }
}
