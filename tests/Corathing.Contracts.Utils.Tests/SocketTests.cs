using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using System.Text;

using Corathing.Contracts.Bases;
using Corathing.Contracts.Live;
using Corathing.Widgets.Basics.DataSources.Links;
using Corathing.Widgets.Basics.DataSources.Sockets;

namespace Corathing.Contracts.Utils.Tests;

public class LinkPayloadTests
{
    [Theory]
    [InlineData("hi", LinkLineEnding.None, "68 69")]
    [InlineData("hi", LinkLineEnding.Lf, "68 69 0A")]
    [InlineData("hi", LinkLineEnding.CrLf, "68 69 0D 0A")]
    public void Text_is_utf8_with_line_ending(string text, LinkLineEnding ending, string expectedHex)
    {
        var bytes = LinkPayload.Encode(text, LinkPayloadFormat.Text, ending);
        Assert.Equal(expectedHex, LinkPayload.Decode(bytes, LinkPayloadFormat.Hex));
    }

    [Theory]
    [InlineData("01 a0 FF", new byte[] { 0x01, 0xA0, 0xFF })]
    [InlineData("0x01,0xA0-ff", new byte[] { 0x01, 0xA0, 0xFF })]
    [InlineData("01:02", new byte[] { 0x01, 0x02 })]
    [InlineData("", new byte[0])]
    public void Hex_ignores_separators_and_never_adds_line_ending(string text, byte[] expected)
    {
        Assert.Equal(expected, LinkPayload.Encode(text, LinkPayloadFormat.Hex, LinkLineEnding.CrLf));
    }

    [Theory]
    [InlineData("0G")]
    [InlineData("ABC")]
    public void Hex_rejects_bad_digits_and_odd_length(string text)
    {
        Assert.Throws<FormatException>(() => LinkPayload.Encode(text, LinkPayloadFormat.Hex, LinkLineEnding.None));
    }

    [Fact]
    public void Framer_splits_lines_across_chunks_and_strips_carriage_return()
    {
        var framer = new LinkFramer(LinkLineEnding.Lf);
        Assert.Empty(framer.Push("hel"u8));
        var messages = framer.Push("lo\r\nworld\n\npart"u8);
        Assert.Equal(["hello", "world", ""], messages.Select(m => Encoding.UTF8.GetString(m)));
        Assert.Equal(["partial"], framer.Push("ial\n"u8).Select(m => Encoding.UTF8.GetString(m)));
    }

    [Fact]
    public void Framer_with_carriage_return_splits_on_it_and_drops_following_newline()
    {
        var framer = new LinkFramer(LinkLineEnding.Cr);
        var messages = framer.Push("OK\r\nPWR=1\rpart"u8);
        Assert.Equal(["OK", "PWR=1"], messages.Select(m => Encoding.UTF8.GetString(m)));
    }

    [Fact]
    public void Framer_without_line_ending_passes_chunks_and_caps_long_lines()
    {
        Assert.Single(new LinkFramer(LinkLineEnding.None).Push("a\nb"u8));

        var framer = new LinkFramer(LinkLineEnding.Lf);
        var messages = framer.Push(new byte[LinkFramer.MaximumMessageLength + 10]);
        Assert.Single(messages);
        Assert.Equal(LinkFramer.MaximumMessageLength, messages[0].Length);
    }
}

/// <summary>
/// 루프백 주소로 실제 연결해서 소켓 데이터소스를 검증한다.
/// </summary>
public class SocketDataSourceTests
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(10);

    public SocketDataSourceTests()
    {
        // 다른 스레드에서 온 값을 그 자리에서 받도록 (UI 스레드로 넘기는 경로는 LiveDataTests 가 검증).
        SynchronizationContext.SetSynchronizationContext(null);
    }

    private static SocketDataSourceContext Create(SocketDataSourceOption option)
    {
        var context = new SocketDataSourceContext();
        option.Host ??= "127.0.0.1";
        option.ReconnectSeconds = 0;
        context.OnStateChanged(new DataSourceState { CoreSettings = new DataSourceCoreState(), CustomSettigns = option });
        return context;
    }

    private static async Task Until(Func<bool> condition)
    {
        var deadline = DateTime.UtcNow + Timeout;
        while (!condition())
        {
            if (DateTime.UtcNow > deadline)
                throw new TimeoutException("condition not met");
            await Task.Delay(10);
        }
    }

    private static async Task<string> ReadLineAsync(StreamReader reader)
        => await reader.ReadLineAsync().WaitAsync(Timeout) ?? "<closed>";

    [Fact]
    public async Task Tcp_connects_while_subscribed_receives_lines_and_sends()
    {
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        try
        {
            var port = ((IPEndPoint)listener.LocalEndpoint).Port;
            var context = Create(new SocketDataSourceOption { Port = port });
            var received = new ConcurrentQueue<string>();

            using var subscription = context.Subscribe(LinkPoints.Received, u => received.Enqueue(u.Value.Text ?? ""));
            using var server = await listener.AcceptTcpClientAsync().WaitAsync(Timeout);
            await Until(() => context.GetLatest(LinkPoints.Connected)?.Boolean == true);

            var stream = server.GetStream();
            await stream.WriteAsync("hello\r\nwor"u8.ToArray());
            await stream.WriteAsync("ld\n"u8.ToArray());
            await Until(() => received.Count == 2);
            Assert.Equal(["hello", "world"], received);
            Assert.Equal("world", context.GetLatest(LinkPoints.Received)!.Text);

            var result = await context.InvokeAsync(LinkPoints.Send, new Dictionary<string, string> { ["value"] = "ping" });
            Assert.True(result.Success, result.Message);
            using var reader = new StreamReader(stream);
            Assert.Equal("ping", await ReadLineAsync(reader));
            Assert.Equal("ping", context.GetLatest(LinkPoints.Sent)!.Text);

            // 토글로 끊으면 상대는 연결 종료를 본다.
            result = await context.InvokeAsync(LiveActions.Toggle, new Dictionary<string, string> { ["point"] = "connected" });
            Assert.True(result.Success, result.Message);
            Assert.Equal(false, context.GetLatest(LinkPoints.Connected)!.Boolean);
            Assert.Equal("<closed>", await ReadLineAsync(reader));
        }
        finally
        {
            listener.Stop();
        }
    }

    [Fact]
    public async Task Send_without_subscribers_connects_only_for_that_message()
    {
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        try
        {
            var context = Create(new SocketDataSourceOption
            {
                Port = ((IPEndPoint)listener.LocalEndpoint).Port,
                LineEnding = LinkLineEnding.CrLf,
            });

            var accept = listener.AcceptTcpClientAsync();
            var result = await context.InvokeAsync(LinkPoints.Send, new Dictionary<string, string> { ["value"] = "once" });
            Assert.True(result.Success, result.Message);

            using var server = await accept.WaitAsync(Timeout);
            using var reader = new StreamReader(server.GetStream());
            Assert.Equal("once", await ReadLineAsync(reader));
            Assert.Equal("<closed>", await ReadLineAsync(reader));
            Assert.Equal(false, context.GetLatest(LinkPoints.Connected)!.Boolean);
        }
        finally
        {
            listener.Stop();
        }
    }

    [Fact]
    public async Task Failed_connection_is_reported_by_the_action_and_status()
    {
        // 열었다 닫은 포트는 (거의 확실히) 아무도 듣지 않는다.
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        listener.Stop();

        var context = Create(new SocketDataSourceOption { Port = port });
        var result = await context.InvokeAsync(LiveActions.Set, new Dictionary<string, string> { ["point"] = "connected", ["value"] = "on" });

        Assert.False(result.Success);
        Assert.Contains($":{port}", result.Message);
        Assert.Equal(false, context.GetLatest(LinkPoints.Connected)!.Boolean);
        Assert.Contains($":{port}", context.GetLatest(LinkPoints.Status)!.Text);
    }

    [Fact]
    public async Task Invalid_requests_fail_without_connecting()
    {
        var context = Create(new SocketDataSourceOption { Port = 0 });
        var noAddress = await context.InvokeAsync(LinkPoints.Send, new Dictionary<string, string> { ["value"] = "x" });
        Assert.Equal("set host and port", noAddress.Message);

        var wrongPoint = await context.InvokeAsync(LiveActions.Set, new Dictionary<string, string> { ["point"] = "received", ["value"] = "1" });
        Assert.False(wrongPoint.Success);

        var hex = Create(new SocketDataSourceOption { Port = 9, Format = LinkPayloadFormat.Hex });
        var badHex = await hex.InvokeAsync(LinkPoints.Send, new Dictionary<string, string> { ["value"] = "zz" });
        Assert.False(badHex.Success);
        Assert.Contains("hex", badHex.Message);
    }

    [Fact]
    public async Task Udp_sends_datagrams_and_receives_replies()
    {
        using var server = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0));
        var port = ((IPEndPoint)server.Client.LocalEndPoint!).Port;
        var context = Create(new SocketDataSourceOption
        {
            Protocol = SocketProtocol.Udp,
            Port = port,
            Format = LinkPayloadFormat.Hex,
        });
        var received = new ConcurrentQueue<string>();
        using var subscription = context.Subscribe(LinkPoints.Received, u => received.Enqueue(u.Value.Text ?? ""));
        await Until(() => context.GetLatest(LinkPoints.Connected)?.Boolean == true);

        var result = await context.InvokeAsync(LinkPoints.Send, new Dictionary<string, string> { ["value"] = "01 02" });
        Assert.True(result.Success, result.Message);
        var datagram = await server.ReceiveAsync().WaitAsync(Timeout);
        Assert.Equal(new byte[] { 1, 2 }, datagram.Buffer);

        await server.SendAsync(new byte[] { 0xAB, 0xCD }, datagram.RemoteEndPoint);
        await Until(() => !received.IsEmpty);
        Assert.Equal("AB CD", received.Single());
    }
}
