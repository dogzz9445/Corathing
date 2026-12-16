using System.Diagnostics;
using System.IO;
using System.Net.Sockets;

using Corathing.Contracts.Attributes;
using Corathing.Contracts.Bases;
using Corathing.Contracts.DataContexts;
using Corathing.Contracts.Live;
using Corathing.Contracts.Services;

namespace Corathing.Widgets.Basics.DataSources.Sockets;

/// <summary>
/// TCP 또는 UDP 로 장치·서버에 붙어서 메시지를 보내고, 받은 메시지를 포인트로 내놓는다.
/// <para>
/// 포인트: <c>connected</c> (참거짓, 쓸 수 있음: set/toggle 로 연결·끊기), <c>received</c> (마지막으로 받은 메시지),
/// <c>sent</c> (마지막으로 보낸 메시지), <c>status</c> (연결 상태나 마지막 오류).
/// 액션: <c>send</c> (value: 보낼 글자 또는 16진수), <c>set</c> (point=connected, value), <c>toggle</c> (point=connected).
/// </para>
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
public class SocketDataSourceContext : LiveDataSourceContext
{
    public const string Connected = "connected";
    public const string Received = "received";
    public const string Sent = "sent";
    public const string Status = "status";
    public const string Send = "send";

    private static readonly LivePointInfo[] SocketPoints =
    [
        new(Connected, "Connected", LiveValueKind.Boolean, Description: "Set or toggle to connect or disconnect.", Writable: true),
        new(Received, "Received", LiveValueKind.Text, Description: "Last message received."),
        new(Sent, "Sent", LiveValueKind.Text, Description: "Last message sent."),
        new(Status, "Status", LiveValueKind.Text, Description: "Connection state or last error."),
    ];

    private static readonly LiveActionInfo[] SupportedActions =
    [
        new(Send, "Send", "Send a message.",
        [
            new LiveActionParameter(LiveActions.ValueArgument, "Text, or hex bytes when the format is Hex.", Required: true),
        ]),
        new(LiveActions.Set, "Set", "Connect (value true) or disconnect (value false).",
        [
            new LiveActionParameter(LiveActions.PointArgument, "Only 'connected'.", Required: true),
            new LiveActionParameter(LiveActions.ValueArgument, "true or false.", Required: true),
        ]),
        new(LiveActions.Toggle, "Toggle", "Connect or disconnect.",
        [
            new LiveActionParameter(LiveActions.PointArgument, "Only 'connected'.", Required: true),
        ]),
    ];

    private readonly SemaphoreSlim _connectLock = new(1, 1);
    private readonly object _sync = new();
    private SocketDataSourceOption _option = new();
    private Connection? _connection;
    private CancellationTokenSource? _reconnect;

    /// <summary>
    /// 사용자가 끊었음. 다시 연결하지 않고, 위젯이 새로 구독해도 자동으로 붙지 않는다 (토글로 다시 켤 때까지).
    /// </summary>
    private bool _userDisconnected;

    public SocketDataSourceContext()
    {
        Hub.SetPoints(SocketPoints);
        PublishConnected(false, "not connected");
    }

    public override IReadOnlyList<LiveActionInfo> Actions => SupportedActions;

    public override void OnStateChanged(DataSourceState state)
    {
        var option = state.CustomSettigns as SocketDataSourceOption ?? new SocketDataSourceOption();
        var changed = option.Protocol != _option.Protocol || option.Host != _option.Host || option.Port != _option.Port
            || option.LocalPort != _option.LocalPort || option.LineEnding != _option.LineEnding || option.Format != _option.Format;
        _option = option;
        Hub.HistoryCapacity = Math.Clamp(option.HistoryLength, 2, 1_000);

        // 주소가 바뀌었으면 새 주소로 다시 붙는다.
        if (changed && IsConnected)
        {
            Disconnect("settings changed");
            if (IsLive && _option.AutoConnect)
                _ = ConnectAsync(CancellationToken.None);
        }
    }

    protected override void OnStartLive()
    {
        if (_option.AutoConnect && !_userDisconnected)
            _ = ConnectAsync(CancellationToken.None);
    }

    protected override void OnStopLive()
    {
        CancelReconnect();
        Disconnect("not connected");
    }

    public override void OnDestroy()
    {
        base.OnDestroy();
        CancelReconnect();
        Disconnect("not connected");
    }

    private bool IsConnected
    {
        get
        {
            lock (_sync)
                return _connection != null;
        }
    }

    protected override async Task<LiveActionResult> OnInvokeAsync(
        LiveActionInfo action, IReadOnlyDictionary<string, string> arguments, CancellationToken cancellationToken)
    {
        if (action.Id == Send)
            return await SendAsync(arguments[LiveActions.ValueArgument], cancellationToken);

        var point = arguments[LiveActions.PointArgument].Trim();
        if (point != Connected)
            return LiveActionResult.Fail($"only '{Connected}' can be changed");

        bool wanted;
        if (action.Id == LiveActions.Toggle)
            wanted = !IsConnected;
        else if (!SocketValues.TryParseBoolean(arguments[LiveActions.ValueArgument], out wanted))
            return LiveActionResult.Fail($"'{arguments[LiveActions.ValueArgument]}' is not true/false");

        if (!wanted)
        {
            _userDisconnected = true;
            CancelReconnect();
            Disconnect("disconnected");
            return LiveActionResult.Ok("disconnected");
        }

        _userDisconnected = false;
        var error = await ConnectAsync(cancellationToken);
        return error == null ? LiveActionResult.Ok("connected") : LiveActionResult.Fail(error);
    }

    private async Task<LiveActionResult> SendAsync(string text, CancellationToken cancellationToken)
    {
        byte[] bytes;
        try
        {
            bytes = SocketPayload.Encode(text, _option.Format, _option.LineEnding);
        }
        catch (FormatException ex)
        {
            return LiveActionResult.Fail(ex.Message);
        }

        // 구독자가 없어서 연결이 없으면 보낼 때만 잠깐 붙는다.
        var temporary = !IsConnected;
        if (temporary)
        {
            var error = await ConnectAsync(cancellationToken);
            if (error != null)
                return LiveActionResult.Fail(error);
        }

        Connection? connection;
        lock (_sync)
            connection = _connection;
        if (connection == null)
            return LiveActionResult.Fail("not connected");

        try
        {
            await connection.SendAsync(bytes, cancellationToken);
            Hub.Publish(Sent, LiveValue.FromText(text));
            return LiveActionResult.Ok($"sent {bytes.Length} bytes");
        }
        catch (Exception ex) when (ex is SocketException or IOException or ObjectDisposedException or InvalidOperationException)
        {
            Lost(connection, ex.Message);
            return LiveActionResult.Fail(ex.Message);
        }
        finally
        {
            if (temporary && !IsLive)
                Disconnect("not connected");
        }
    }

    /// <summary>
    /// 연결한다. 이미 연결돼 있으면 그대로. 실패하면 이유를, 성공하면 null.
    /// </summary>
    private async Task<string?> ConnectAsync(CancellationToken cancellationToken)
    {
        await _connectLock.WaitAsync(cancellationToken);
        try
        {
            if (IsConnected)
                return null;

            var option = _option;
            if (string.IsNullOrWhiteSpace(option.Host) || option.Port is < SocketDataSourceOption.MinimumPort or > SocketDataSourceOption.MaximumPort)
            {
                PublishConnected(false, "set host and port");
                return "set host and port";
            }

            var target = SocketValues.Describe(option.Protocol, option.Host, option.Port);
            PublishConnected(false, $"connecting to {target}");
            try
            {
                using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                timeout.CancelAfter(TimeSpan.FromSeconds(Math.Clamp(option.ConnectTimeoutSeconds, 1, 60)));
                var connection = await Connection.OpenAsync(option, timeout.Token);
                lock (_sync)
                    _connection = connection;
                PublishConnected(true, $"connected to {target}");
                _ = ReceiveLoopAsync(connection, option);
                return null;
            }
            catch (Exception ex) when (ex is SocketException or IOException or OperationCanceledException or ArgumentException)
            {
                var reason = ex is OperationCanceledException && !cancellationToken.IsCancellationRequested
                    ? $"{target}: timed out" : $"{target}: {ex.Message}";
                PublishConnected(false, reason);
                ScheduleReconnect();
                return reason;
            }
        }
        finally
        {
            _connectLock.Release();
        }
    }

    private async Task ReceiveLoopAsync(Connection connection, SocketDataSourceOption option)
    {
        // 줄로 나누는 건 TCP 글자일 때만. UDP 는 데이터그램 하나가 메시지이고, Hex(바이너리)는 0x0A 가 데이터일 수 있다.
        var framer = new SocketFramer(option.Protocol == SocketProtocol.Tcp && option.Format == SocketPayloadFormat.Text
            ? option.LineEnding : SocketLineEnding.None);
        try
        {
            while (true)
            {
                var chunk = await connection.ReceiveAsync();
                if (chunk == null)
                {
                    Lost(connection, "closed by the other side");
                    return;
                }
                var messages = framer.Push(chunk);
                if (messages.Count > 0)
                {
                    var now = DateTimeOffset.Now;
                    // 한 번에 여러 줄이 오면 이력에는 모두, 화면에는 마지막 것.
                    foreach (var message in messages)
                        Hub.Publish(Received, LiveValue.FromText(SocketPayload.Decode(message, option.Format), now));
                }
            }
        }
        catch (Exception ex) when (ex is SocketException or IOException or ObjectDisposedException or OperationCanceledException)
        {
            Lost(connection, ex.Message);
        }
    }

    /// <summary>
    /// 연결이 저절로 끊김. 이미 다른 연결로 바뀌었거나 우리가 끊은 거면 무시.
    /// </summary>
    private void Lost(Connection connection, string reason)
    {
        lock (_sync)
        {
            if (!ReferenceEquals(_connection, connection))
                return;
            _connection = null;
        }
        connection.Dispose();
        Debug.WriteLine($"[Socket] {Name}: {reason}");
        PublishConnected(false, reason);
        ScheduleReconnect();
    }

    private void Disconnect(string status)
    {
        Connection? connection;
        lock (_sync)
        {
            connection = _connection;
            _connection = null;
        }
        connection?.Dispose();
        PublishConnected(false, status);
    }

    private void ScheduleReconnect()
    {
        var seconds = _option.ReconnectSeconds;
        if (seconds <= 0 || !IsLive || !_option.AutoConnect || _userDisconnected)
            return;
        CancelReconnect();
        var cts = new CancellationTokenSource();
        _reconnect = cts;
        _ = Task.Delay(TimeSpan.FromSeconds(Math.Clamp(seconds, 1, 3_600)), cts.Token).ContinueWith(t =>
        {
            if (!t.IsCanceled && IsLive && !_userDisconnected)
                _ = ConnectAsync(CancellationToken.None);
        }, TaskScheduler.Default);
    }

    private void CancelReconnect()
    {
        _reconnect?.Cancel();
        _reconnect = null;
    }

    private void PublishConnected(bool connected, string status)
    {
        var now = DateTimeOffset.Now;
        Hub.Publish(
        [
            new LivePointUpdate(Connected, LiveValue.FromBoolean(connected, now)),
            new LivePointUpdate(Status, LiveValue.FromText(status, now)),
        ]);
    }

    /// <summary>
    /// TCP 스트림 또는 UDP 소켓 하나.
    /// </summary>
    private sealed class Connection : IDisposable
    {
        private readonly TcpClient? _tcp;
        private readonly NetworkStream? _stream;
        private readonly UdpClient? _udp;
        private readonly CancellationTokenSource _closed = new();
        private readonly byte[] _buffer = new byte[8 * 1024];

        private const int SioUdpConnReset = -1744830452;

        private Connection(TcpClient tcp)
        {
            _tcp = tcp;
            _stream = tcp.GetStream();
        }

        private Connection(UdpClient udp)
        {
            _udp = udp;
        }

        public static async Task<Connection> OpenAsync(SocketDataSourceOption option, CancellationToken cancellationToken)
        {
            if (option.Protocol == SocketProtocol.Udp)
            {
                var udp = new UdpClient(Math.Clamp(option.LocalPort, 0, SocketDataSourceOption.MaximumPort));
                try
                {
                    // Windows 는 상대 포트가 닫혀 있다는 ICMP 를 받으면 다음 수신을 실패시킨다. 장치가 늦게 켜져도 끊기지 않게 끈다.
                    if (OperatingSystem.IsWindows())
                        udp.Client.IOControl(SioUdpConnReset, [0, 0, 0, 0], null);
                    var addresses = await System.Net.Dns.GetHostAddressesAsync(option.Host!, cancellationToken);
                    var address = addresses.FirstOrDefault(a => a.AddressFamily == AddressFamily.InterNetwork) ?? addresses.First();
                    udp.Connect(address, option.Port);
                    return new Connection(udp);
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
                return new Connection(tcp);
            }
            catch
            {
                tcp.Dispose();
                throw;
            }
        }

        public async Task SendAsync(byte[] bytes, CancellationToken cancellationToken)
        {
            if (_stream != null)
                await _stream.WriteAsync(bytes, cancellationToken);
            else
                await _udp!.SendAsync(bytes, cancellationToken);
        }

        /// <summary>
        /// 받은 바이트. 상대가 TCP 연결을 닫으면 null.
        /// </summary>
        public async Task<byte[]?> ReceiveAsync()
        {
            if (_stream != null)
            {
                var read = await _stream.ReadAsync(_buffer, _closed.Token);
                return read == 0 ? null : _buffer.AsSpan(0, read).ToArray();
            }
            var result = await _udp!.ReceiveAsync(_closed.Token);
            return result.Buffer;
        }

        public void Dispose()
        {
            _closed.Cancel();
            _stream?.Dispose();
            _tcp?.Dispose();
            _udp?.Dispose();
        }
    }
}
