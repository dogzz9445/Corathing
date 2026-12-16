using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;

using Corathing.Contracts.Bases;
using Corathing.Contracts.Live;
using Corathing.Widgets.Basics.DataSources.Links;
using Corathing.Widgets.Basics.DataSources.Sockets;

namespace Corathing.Contracts.Utils.Tests;

public class DevicePointMapTests
{
    private static readonly DateTimeOffset Now = DateTimeOffset.UnixEpoch;

    private static DevicePointDefinition Power() => new()
    {
        Id = "power",
        Kind = LiveValueKind.Boolean,
        Set = "PWR {value}",
        Query = "PWR?",
        Read = @"^PWR=(\w+)$",
        OnText = "ON",
        OffText = "OFF",
    };

    [Fact]
    public void Map_drops_bad_reserved_duplicate_ids_and_bad_patterns()
    {
        var map = new DevicePointMap(
        [
            Power(),
            new() { Id = "connected" },
            new() { Id = "power" },
            new() { Id = "9lives" },
            new() { Id = "temp", Read = "(" },
        ], LinkPoints.Reserved);

        Assert.Equal(["power"], map.Definitions.Select(d => d.Id));
        Assert.Equal(4, map.Problems.Count);
        Assert.Contains(map.Problems, p => p.Contains("reserved"));
        Assert.Contains(map.Problems, p => p.Contains("read pattern"));
    }

    [Fact]
    public void Points_with_a_set_template_are_writable()
    {
        var map = new DevicePointMap([Power(), new() { Id = "temp", Kind = LiveValueKind.Number, Read = "T=(.*)" }], []);
        var points = map.ToPoints().ToDictionary(p => p.Id);
        Assert.True(points["power"].Writable);
        Assert.False(points["temp"].Writable);
        Assert.Equal(["PWR?"], map.Queries);
    }

    [Theory]
    [InlineData("true", "PWR ON", true)]
    [InlineData("off", "PWR OFF", false)]
    [InlineData("ON", "PWR ON", true)]
    public void Boolean_set_uses_on_off_text(string value, string message, bool expected)
    {
        Assert.True(DevicePointMap.TryFormatSet(Power(), value, out var text, out var live, out _));
        Assert.Equal(message, text);
        Assert.Equal(expected, live.Boolean);
    }

    [Fact]
    public void Number_set_checks_range_and_uses_invariant_format()
    {
        var volume = new DevicePointDefinition { Id = "vol", Kind = LiveValueKind.Number, Set = "VOL {value};", Minimum = 0, Maximum = 100 };
        Assert.True(DevicePointMap.TryFormatSet(volume, "12.5", out var text, out _, out _));
        Assert.Equal("VOL 12.5;", text);
        Assert.False(DevicePointMap.TryFormatSet(volume, "101", out _, out _, out var error));
        Assert.Contains("outside", error);
        Assert.False(DevicePointMap.TryFormatSet(volume, "loud", out _, out _, out _));
        Assert.False(DevicePointMap.TryFormatSet(new DevicePointDefinition { Id = "ro" }, "1", out _, out _, out var readOnly));
        Assert.Contains("read-only", readOnly);
    }

    [Fact]
    public void Match_reads_named_group_first_group_or_whole_match()
    {
        var map = new DevicePointMap(
        [
            Power(),
            new() { Id = "temp", Kind = LiveValueKind.Number, Read = @"T=(?<value>-?[\d.]+)C" },
            new() { Id = "mode", Kind = LiveValueKind.Text, Read = "MODE [A-Z]+" },
        ], []);

        Assert.Equal(true, map.Match("PWR=ON", Now).Single().Value.Boolean);
        Assert.Equal(-3.5, map.Match("T=-3.5C", Now).Single().Value.Number);
        Assert.Equal("MODE AUTO", map.Match("MODE AUTO", Now).Single().Value.Text);
        Assert.Empty(map.Match("unrelated", Now));

        var bad = map.Match("PWR=MAYBE", Now).Single();
        Assert.False(bad.Value.IsGood);
    }
}

/// <summary>
/// 루프백 TCP 로 글자 명령을 쓰는 가짜 장치를 띄워 장치 포인트를 검증한다.
/// </summary>
public class DevicePointLinkTests
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(10);

    public DevicePointLinkTests()
    {
        SynchronizationContext.SetSynchronizationContext(null);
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

    /// <summary>
    /// PWR? → PWR=0|1, PWR 0|1 → OK (값 바뀜), VOL n → 답 없음.
    /// </summary>
    private sealed class FakeDevice : IAsyncDisposable
    {
        private readonly TcpListener _listener = new(IPAddress.Loopback, 0);
        private readonly CancellationTokenSource _stop = new();
        private TcpClient? _client;
        private StreamWriter? _writer;

        public FakeDevice()
        {
            _listener.Start();
            _ = RunAsync();
        }

        public int Port => ((IPEndPoint)_listener.LocalEndpoint).Port;

        public ConcurrentQueue<string> Commands { get; } = new();

        public bool Power { get; private set; }

        public async Task SayAsync(string line)
        {
            await Until(() => _writer != null);
            await _writer!.WriteLineAsync(line);
        }

        private async Task RunAsync()
        {
            try
            {
                _client = await _listener.AcceptTcpClientAsync(_stop.Token);
                var stream = _client.GetStream();
                using var reader = new StreamReader(stream);
                _writer = new StreamWriter(stream) { AutoFlush = true, NewLine = "\n" };
                while (await reader.ReadLineAsync(_stop.Token) is { } line)
                {
                    Commands.Enqueue(line);
                    if (line == "PWR?")
                        await _writer.WriteLineAsync($"PWR={(Power ? 1 : 0)}");
                    else if (line.StartsWith("PWR ", StringComparison.Ordinal))
                    {
                        Power = line == "PWR 1";
                        await _writer.WriteLineAsync("OK");
                    }
                }
            }
            catch (Exception ex) when (ex is OperationCanceledException or IOException or SocketException or ObjectDisposedException)
            {
            }
        }

        public ValueTask DisposeAsync()
        {
            _stop.Cancel();
            _client?.Dispose();
            _listener.Stop();
            return ValueTask.CompletedTask;
        }
    }

    [Fact]
    public async Task Device_points_query_on_connect_set_confirm_and_trust_unanswered_sets()
    {
        await using var device = new FakeDevice();
        var context = new SocketDataSourceContext();
        context.OnStateChanged(new DataSourceState
        {
            CoreSettings = new DataSourceCoreState(),
            CustomSettigns = new SocketDataSourceOption
            {
                Host = "127.0.0.1",
                Port = device.Port,
                ReconnectSeconds = 0,
                Points =
                [
                    new() { Id = "power", Kind = LiveValueKind.Boolean, Set = "PWR {value}", Query = "PWR?", Read = @"^PWR=(\d)$" },
                    new() { Id = "volume", Kind = LiveValueKind.Number, Set = "VOL {value}", Minimum = 0, Maximum = 100 },
                    new() { Id = "temp", Kind = LiveValueKind.Number, Read = @"^T=(?<value>[-\d.]+)$" },
                ],
            },
        });
        Assert.Contains(context.Points, p => p.Id == "power" && p.Writable);

        using var subscription = context.Subscribe(null, _ => { });

        // 연결 직후 물어보고, 답으로 값이 생긴다.
        await Until(() => context.GetLatest("power")?.Boolean == false);
        Assert.Equal("PWR?", device.Commands.First());

        // toggle: 명령을 보내고 바로 다시 물어서 확인한다.
        var result = await context.InvokeAsync(LiveActions.Toggle, new Dictionary<string, string> { ["point"] = "power" });
        Assert.True(result.Success, result.Message);
        await Until(() => context.GetLatest("power")?.Boolean == true);
        Assert.True(device.Power);
        Assert.Contains("PWR 1", device.Commands);

        // 답하지 않는 포인트는 보낸 값을 그대로 믿는다.
        result = await context.InvokeAsync(LiveActions.Set, new Dictionary<string, string> { ["point"] = "volume", ["value"] = "30" });
        Assert.True(result.Success, result.Message);
        Assert.Equal(30, context.GetLatest("volume")!.Number);
        await Until(() => device.Commands.Contains("VOL 30"));

        result = await context.InvokeAsync(LiveActions.Set, new Dictionary<string, string> { ["point"] = "volume", ["value"] = "200" });
        Assert.False(result.Success);
        Assert.Equal(30, context.GetLatest("volume")!.Number);

        // 장치가 스스로 보내는 값도 읽는다. 읽기 전용 포인트는 set 할 수 없다.
        await device.SayAsync("T=21.5");
        await Until(() => context.GetLatest("temp")?.Number == 21.5);
        result = await context.InvokeAsync(LiveActions.Set, new Dictionary<string, string> { ["point"] = "temp", ["value"] = "1" });
        Assert.False(result.Success);
    }

    [Fact]
    public async Task Toggle_of_an_unknown_device_value_fails_instead_of_guessing()
    {
        await using var device = new FakeDevice();
        var context = new SocketDataSourceContext();
        context.OnStateChanged(new DataSourceState
        {
            CoreSettings = new DataSourceCoreState(),
            CustomSettigns = new SocketDataSourceOption
            {
                Host = "127.0.0.1",
                Port = device.Port,
                Points = [new() { Id = "relay", Set = "R {value}", Read = "^R=(\\d)$" }],
            },
        });

        var result = await context.InvokeAsync(LiveActions.Toggle, new Dictionary<string, string> { ["point"] = "relay" });
        Assert.False(result.Success);
        Assert.Contains("unknown", result.Message);
    }

    [Fact]
    public void Device_points_are_ignored_for_hex_format()
    {
        var context = new SocketDataSourceContext();
        context.OnStateChanged(new DataSourceState
        {
            CoreSettings = new DataSourceCoreState(),
            CustomSettigns = new SocketDataSourceOption
            {
                Format = LinkPayloadFormat.Hex,
                Points = [new() { Id = "relay", Set = "01 {value}" }],
            },
        });
        Assert.DoesNotContain(context.Points, p => p.Id == "relay");
        Assert.Contains(context.Problems, p => p.Contains("Text format"));
    }
}
