using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using System.Net.WebSockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;

using Corathing.Contracts.Bases;
using Corathing.Contracts.Live;
using Corathing.Widgets.Basics.DataSources.Obs;

namespace Corathing.Contracts.Utils.Tests;

public class ObsProtocolTests
{
    [Fact]
    public void Authentication_follows_the_obs_websocket_recipe()
    {
        // 문서의 절차를 따로 계산해서 비교: base64(sha256(base64(sha256(password + salt)) + challenge)).
        static string B64Sha(string text) => Convert.ToBase64String(SHA256.HashData(Encoding.UTF8.GetBytes(text)));
        var expected = B64Sha(B64Sha("supersecret" + "lM1GncleQOaCu9lT1yeUZhFYnqhsLLP1G5lAGo3ixaI=")
                              + "+IxH4CnCiqpX1rM9scsNynZzbOe4KhDeYcTNS3PDaeY=");
        Assert.Equal(expected, ObsProtocol.Authenticate("supersecret",
            "lM1GncleQOaCu9lT1yeUZhFYnqhsLLP1G5lAGo3ixaI=", "+IxH4CnCiqpX1rM9scsNynZzbOe4KhDeYcTNS3PDaeY="));
    }

    [Fact]
    public void Identify_needs_a_password_only_when_obs_asks()
    {
        var open = ObsProtocol.BuildIdentify(new JsonObject { ["rpcVersion"] = 1 }, null, out var error);
        Assert.Null(error);
        Assert.Equal(1, open!["op"]!.GetValue<int>());
        Assert.Null(open["d"]!["authentication"]);
        Assert.Equal(ObsProtocol.EventSubscriptions, open["d"]!["eventSubscriptions"]!.GetValue<int>());

        var locked = new JsonObject { ["authentication"] = new JsonObject { ["salt"] = "s", ["challenge"] = "c" } };
        Assert.Null(ObsProtocol.BuildIdentify(locked, "", out error));
        Assert.Contains("password", error);
        var identify = ObsProtocol.BuildIdentify(locked, "pw", out _);
        Assert.Equal(ObsProtocol.Authenticate("pw", "s", "c"), identify!["d"]!["authentication"]!.GetValue<string>());
    }

    [Theory]
    [InlineData("01:02:03.456", "01:02:03")]
    [InlineData("00:00:00", "00:00:00")]
    [InlineData(null, "")]
    public void Timecode_drops_milliseconds(string? timecode, string expected)
        => Assert.Equal(expected, ObsProtocol.FormatTimecode(timecode));

    [Fact]
    public void Request_failures_carry_code_and_comment()
    {
        var response = JsonNode.Parse("""{"requestType":"SetCurrentProgramScene","requestId":"1","requestStatus":{"result":false,"code":600,"comment":"No source was found"}}""")!.AsObject();
        Assert.False(ObsProtocol.IsSuccess(response, out var error));
        Assert.Equal("SetCurrentProgramScene failed (600): No source was found", error);
    }

    [Fact]
    public void Audio_input_lines_and_validation()
    {
        var problems = new List<string>();
        var inputs = ObsProtocol.ParseInputLines("mic = Mic/Aux\n# c\ndesk=Desktop Audio\nbroken\nscene = X\n9x = Y\nmic = Again", problems);
        Assert.Equal(5, inputs.Count);
        var valid = ObsDataSourceContext.ValidInputs(inputs, problems);
        Assert.Equal(["mic", "desk"], valid.Select(i => i.Id));
        Assert.Equal("Desktop Audio", valid[1].Input);
        Assert.Equal(4, problems.Count); // broken, reserved, invalid id, used twice
        Assert.Equal("mic = Mic/Aux" + Environment.NewLine + "desk = Desktop Audio", ObsProtocol.FormatInputLines(valid));
    }
}

/// <summary>
/// 루프백에 가짜 obs-websocket 5 서버를 띄워 OBS 데이터소스를 검증한다.
/// </summary>
public sealed class ObsDataSourceTests : IDisposable
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(10);

    private readonly FakeObs _obs = new();

    public ObsDataSourceTests()
    {
        SynchronizationContext.SetSynchronizationContext(null);
    }

    public void Dispose() => _obs.Dispose();

    private ObsDataSourceContext Create(string? password)
    {
        var context = new ObsDataSourceContext();
        context.OnStateChanged(new DataSourceState
        {
            CoreSettings = new DataSourceCoreState(),
            CustomSettigns = new ObsDataSourceOption
            {
                Port = _obs.Port,
                Password = password,
                ReconnectSeconds = 0,
                PollSeconds = 0,
                AudioInputs = [new ObsAudioInput { Id = "mic", Input = "Mic/Aux" }, new ObsAudioInput { Id = "gone", Input = "Missing" }],
            },
        });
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

    private static Dictionary<string, string> Args(params (string Key, string Value)[] pairs)
        => pairs.ToDictionary(p => p.Key, p => p.Value);

    [Fact]
    public async Task Connects_with_password_reads_state_and_controls_obs()
    {
        _obs.Password = "secret";
        var context = Create("secret");
        Assert.Contains(context.Points, p => p.Id == "mic" && p.Writable);

        using (context.Subscribe(null, _ => { }))
        {
            await Until(() => context.GetLatest(ObsPoints.Scene)?.Text == "Intro");
            await Until(() => context.GetLatest("mic")?.Boolean == false);
            Assert.Equal(true, context.GetLatest(ObsPoints.Connected)!.Boolean);
            Assert.Equal("Intro, Game, BRB", context.GetLatest(ObsPoints.Scenes)!.Text);
            Assert.Equal(false, context.GetLatest(ObsPoints.Streaming)!.Boolean);
            Assert.Equal("00:00:00", context.GetLatest(ObsPoints.StreamTime)!.Text);
            await Until(() => context.GetLatest("gone") is { IsGood: false });
            Assert.Contains("No source", context.GetLatest("gone")!.Error);

            var scene = await context.InvokeAsync(LiveActions.Set, Args(("point", "scene"), ("value", "Game")));
            Assert.True(scene.Success, scene.Message);
            Assert.Equal("Game", _obs.Scene);
            Assert.Equal("Game", context.GetLatest(ObsPoints.Scene)!.Text);

            var mute = await context.InvokeAsync(LiveActions.Toggle, Args(("point", "mic")));
            Assert.True(mute.Success, mute.Message);
            Assert.Equal(true, context.GetLatest("mic")!.Boolean);

            var stream = await context.InvokeAsync(LiveActions.Set, Args(("point", "streaming"), ("value", "on")));
            Assert.True(stream.Success, stream.Message);
            Assert.Contains("StartStream", _obs.Requests);

            // OBS 쪽에서 바뀐 것은 이벤트로 온다.
            await _obs.SendEventAsync("CurrentProgramSceneChanged", new JsonObject { ["sceneName"] = "BRB" });
            await Until(() => context.GetLatest(ObsPoints.Scene)?.Text == "BRB");
            await _obs.SendEventAsync("RecordStateChanged", new JsonObject { ["outputActive"] = true, ["outputState"] = "OBS_WEBSOCKET_OUTPUT_STARTED" });
            await Until(() => context.GetLatest(ObsPoints.Recording)?.Boolean == true);

            var unknown = await context.InvokeAsync(ObsPoints.Request, Args(("value", "Nope")));
            Assert.False(unknown.Success);
            Assert.Contains("204", unknown.Message);

            var raw = await context.InvokeAsync(ObsPoints.Request, Args(("value", "GetInputMute"), ("data", "{\"inputName\":\"Mic/Aux\"}")));
            Assert.True(raw.Success, raw.Message);
            Assert.Contains("\"inputMuted\":true", raw.Message);
        }

        await Until(() => context.GetLatest(ObsPoints.Connected)?.Boolean == false);
    }

    [Fact]
    public async Task Wrong_or_missing_password_is_explained()
    {
        _obs.Password = "secret";
        var wrong = Create("nope");
        var result = await wrong.InvokeAsync(LiveActions.Set, Args(("point", "connected"), ("value", "true")));
        Assert.False(result.Success);
        Assert.Contains("refused the password", result.Message);
        Assert.Equal(false, wrong.GetLatest(ObsPoints.Connected)!.Boolean);

        var missing = Create(null);
        result = await missing.InvokeAsync(LiveActions.Refresh);
        Assert.False(result.Success);
        Assert.Contains("asks for a password", result.Message);
    }

    [Fact]
    public async Task Action_without_subscribers_connects_only_for_that_action()
    {
        var context = Create(null);
        var result = await context.InvokeAsync(LiveActions.Set, Args(("point", "scene"), ("value", "BRB")));
        Assert.True(result.Success, result.Message);
        Assert.Equal("BRB", _obs.Scene);
        Assert.Equal(false, context.GetLatest(ObsPoints.Connected)!.Boolean);
        await Until(() => _obs.OpenSessions == 0);
    }

    /// <summary>
    /// 필요한 요청만 아는 가짜 obs-websocket 5 서버.
    /// </summary>
    private sealed class FakeObs : IDisposable
    {
        private readonly TcpListener _listener = new(IPAddress.Loopback, 0);
        private readonly CancellationTokenSource _stop = new();
        private readonly ConcurrentBag<WebSocket> _sockets = new();
        private int _openSessions;

        public FakeObs()
        {
            _listener.Start();
            _ = AcceptLoopAsync();
        }

        public int Port => ((IPEndPoint)_listener.LocalEndpoint).Port;

        public string? Password { get; set; }

        public string Scene { get; private set; } = "Intro";

        public bool MicMuted { get; private set; }

        public ConcurrentQueue<string> Requests { get; } = new();

        public int OpenSessions => Volatile.Read(ref _openSessions);

        public async Task SendEventAsync(string type, JsonObject data)
        {
            var message = ObsProtocol.Message(ObsProtocol.Event, new JsonObject { ["eventType"] = type, ["eventIntent"] = 0, ["eventData"] = data });
            foreach (var socket in _sockets.Where(s => s.State == WebSocketState.Open))
                await SendAsync(socket, message);
        }

        public void Dispose()
        {
            _stop.Cancel();
            _listener.Stop();
            foreach (var socket in _sockets)
                socket.Abort();
        }

        private async Task AcceptLoopAsync()
        {
            while (!_stop.IsCancellationRequested)
            {
                TcpClient client;
                try
                {
                    client = await _listener.AcceptTcpClientAsync(_stop.Token);
                }
                catch (Exception)
                {
                    return;
                }
                _ = Task.Run(() => ServeAsync(client));
            }
        }

        private async Task ServeAsync(TcpClient client)
        {
            using var _ = client;
            var stream = client.GetStream();
            // 손으로 하는 HTTP 업그레이드.
            var headers = new StringBuilder();
            var buffer = new byte[1];
            while (!headers.ToString().EndsWith("\r\n\r\n", StringComparison.Ordinal))
            {
                if (await stream.ReadAsync(buffer) == 0)
                    return;
                headers.Append((char)buffer[0]);
            }
            var key = headers.ToString().Split("\r\n")
                .First(l => l.StartsWith("Sec-WebSocket-Key:", StringComparison.OrdinalIgnoreCase))[18..].Trim();
            var accept = Convert.ToBase64String(SHA1.HashData(Encoding.ASCII.GetBytes(key + "258EAFA5-E914-47DA-95CA-C5AB0DC85B11")));
            await stream.WriteAsync(Encoding.ASCII.GetBytes(
                "HTTP/1.1 101 Switching Protocols\r\nUpgrade: websocket\r\nConnection: Upgrade\r\n"
                + $"Sec-WebSocket-Accept: {accept}\r\nSec-WebSocket-Protocol: {ObsProtocol.SubProtocol}\r\n\r\n"));

            using var socket = WebSocket.CreateFromStream(stream, new WebSocketCreationOptions { IsServer = true, SubProtocol = ObsProtocol.SubProtocol });
            _sockets.Add(socket);
            Interlocked.Increment(ref _openSessions);
            try
            {
                const string salt = "c2FsdA==";
                const string challenge = "Y2hhbGxlbmdl";
                var hello = new JsonObject { ["obsWebSocketVersion"] = "5.9.9", ["rpcVersion"] = 1 };
                if (Password != null)
                    hello["authentication"] = new JsonObject { ["salt"] = salt, ["challenge"] = challenge };
                await SendAsync(socket, ObsProtocol.Message(ObsProtocol.Hello, hello));

                var identify = await ReceiveAsync(socket);
                if (identify == null)
                    return;
                if (Password != null && identify["d"]?["authentication"]?.GetValue<string>() != ObsProtocol.Authenticate(Password, salt, challenge))
                {
                    await socket.CloseOutputAsync((WebSocketCloseStatus)4009, "Authentication failed.", CancellationToken.None);
                    return;
                }
                await SendAsync(socket, ObsProtocol.Message(ObsProtocol.Identified, new JsonObject { ["negotiatedRpcVersion"] = 1 }));

                while (await ReceiveAsync(socket) is { } message)
                {
                    var d = message["d"]!.AsObject();
                    var type = d["requestType"]!.GetValue<string>();
                    Requests.Enqueue(type);
                    var (ok, code, comment, data) = Answer(type, d["requestData"] as JsonObject);
                    var status = new JsonObject { ["result"] = ok, ["code"] = code };
                    if (comment != null)
                        status["comment"] = comment;
                    var response = new JsonObject { ["requestType"] = type, ["requestId"] = d["requestId"]!.GetValue<string>(), ["requestStatus"] = status };
                    if (data != null)
                        response["responseData"] = data;
                    await SendAsync(socket, ObsProtocol.Message(ObsProtocol.RequestResponse, response));
                }
            }
            catch (Exception exception) when (exception is WebSocketException or IOException or OperationCanceledException)
            {
            }
            finally
            {
                Interlocked.Decrement(ref _openSessions);
            }
        }

        private (bool Ok, int Code, string? Comment, JsonObject? Data) Answer(string type, JsonObject? data)
        {
            var input = data?["inputName"]?.GetValue<string>();
            switch (type)
            {
                case "GetSceneList":
                    return (true, 100, null, new JsonObject
                    {
                        ["currentProgramSceneName"] = Scene,
                        ["scenes"] = new JsonArray(
                            new JsonObject { ["sceneName"] = "Intro", ["sceneIndex"] = 2 },
                            new JsonObject { ["sceneName"] = "Game", ["sceneIndex"] = 1 },
                            new JsonObject { ["sceneName"] = "BRB", ["sceneIndex"] = 0 }),
                    });
                case "GetStreamStatus":
                case "GetRecordStatus":
                    return (true, 100, null, new JsonObject { ["outputActive"] = false, ["outputTimecode"] = "00:00:00.000" });
                case "SetCurrentProgramScene":
                    Scene = data!["sceneName"]!.GetValue<string>();
                    return (true, 100, null, null);
                case "StartStream":
                    return (true, 100, null, null);
                case "GetInputMute" when input == "Mic/Aux":
                    return (true, 100, null, new JsonObject { ["inputMuted"] = MicMuted });
                case "ToggleInputMute" when input == "Mic/Aux":
                    MicMuted = !MicMuted;
                    return (true, 100, null, new JsonObject { ["inputMuted"] = MicMuted });
                case "GetInputMute":
                case "ToggleInputMute":
                case "SetInputMute":
                    return (false, 600, "No source was found by the name of `" + input + "`.", null);
                default:
                    return (false, 204, "Your request type is not valid.", null);
            }
        }

        private static async Task SendAsync(WebSocket socket, JsonObject message)
            => await socket.SendAsync(Encoding.UTF8.GetBytes(message.ToJsonString()), WebSocketMessageType.Text, true, CancellationToken.None);

        private static async Task<JsonObject?> ReceiveAsync(WebSocket socket)
        {
            var buffer = new byte[64 * 1024];
            var result = await socket.ReceiveAsync(buffer, CancellationToken.None);
            if (result.MessageType == WebSocketMessageType.Close)
                return null;
            return JsonNode.Parse(Encoding.UTF8.GetString(buffer, 0, result.Count))!.AsObject();
        }
    }
}
