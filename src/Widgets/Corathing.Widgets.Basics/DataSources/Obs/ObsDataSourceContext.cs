using System.Collections.Concurrent;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json.Nodes;

using Corathing.Contracts.Attributes;
using Corathing.Contracts.Bases;
using Corathing.Contracts.DataContexts;
using Corathing.Contracts.Live;
using Corathing.Contracts.Services;
using Corathing.Widgets.Basics.DataSources.Links;

namespace Corathing.Widgets.Basics.DataSources.Obs;

// Windows/WPF 에 의존하지 않는다 (테스트 프로젝트가 이 파일을 링크해서 가짜 OBS 서버로 검증).

/// <summary>
/// 포인트·액션 이름.
/// </summary>
public static class ObsPoints
{
    public const string Connected = "connected";
    public const string Status = "status";
    public const string Scene = "scene";
    public const string Scenes = "scenes";
    public const string Streaming = "streaming";
    public const string Recording = "recording";
    public const string StreamTime = "streamTime";
    public const string RecordTime = "recordTime";

    /// <summary>
    /// 아무 obs-websocket 요청이나 보내는 액션.
    /// </summary>
    public const string Request = "request";

    public const string DataArgument = "data";

    public static readonly IReadOnlyCollection<string> Reserved =
        [Connected, Status, Scene, Scenes, Streaming, Recording, StreamTime, RecordTime];
}

/// <summary>
/// OBS Studio 를 obs-websocket 5 (OBS 28 이상 내장)로 다룬다: 장면 전환, 방송·녹화 시작/정지, 마이크 음소거.
/// <para>
/// 포인트: <c>connected</c> (참거짓, 쓸 수 있음), <c>status</c>, <c>scene</c> (지금 장면 이름, 쓸 수 있음),
/// <c>scenes</c> (장면 이름들, 쉼표로), <c>streaming</c>·<c>recording</c> (참거짓, 쓸 수 있음: 시작/정지),
/// <c>streamTime</c>·<c>recordTime</c> ("01:02:03"), 그리고 옵션 <c>audioInputs</c> 의 id (참거짓 = 음소거됨, 쓸 수 있음).
/// 액션: <c>set</c> (point, value), <c>toggle</c> (point), <c>refresh</c>, <c>request</c> (value: 요청 이름, data: JSON 객체).
/// </para>
/// 구독하는 위젯이 있는 동안 연결해 둔다. 연결 없이 액션이 오면 그 동안만 연결한다.
/// </summary>
[EntryCoraDataSource(
    dataSourceType: typeof(ObsDataSourceContext),
    optionType: typeof(ObsDataSourceOption),
    settingsContextType: typeof(ObsDataSourceOptionContext),
    name: "OBS Studio",
    description: "Switches scenes, starts streaming or recording and mutes inputs in OBS (obs-websocket 5).",
    defaultTitle: "OBS"
)]
[EntryCoraDataSourceDefaultTitle(ApplicationLanguage.en_US, "OBS")]
[EntryCoraDataSourceDefaultTitle(ApplicationLanguage.ko_KR, "OBS")]
[EntryCoraDataSourceName(ApplicationLanguage.en_US, "OBS Studio")]
[EntryCoraDataSourceName(ApplicationLanguage.ko_KR, "OBS 스튜디오")]
[EntryCoraDataSourceDescription(ApplicationLanguage.en_US, "Switches scenes, starts streaming or recording and mutes inputs in OBS (obs-websocket 5).")]
[EntryCoraDataSourceDescription(ApplicationLanguage.ko_KR, "OBS 의 장면 전환, 방송·녹화 시작/정지, 입력 음소거를 합니다 (obs-websocket 5).")]
public class ObsDataSourceContext : LiveDataSourceContext
{
    private const int MaximumMessageBytes = 4 * 1024 * 1024;
    private static readonly TimeSpan RequestTimeout = TimeSpan.FromSeconds(10);

    private static readonly LivePointInfo[] BasePoints =
    [
        new(ObsPoints.Connected, "Connected", LiveValueKind.Boolean, Description: "Set or toggle to connect or disconnect.", Writable: true),
        new(ObsPoints.Status, "Status", LiveValueKind.Text, Description: "Connection state or last error."),
        new(ObsPoints.Scene, "Scene", LiveValueKind.Text, Description: "Current program scene. Set it to switch scenes.", Writable: true),
        new(ObsPoints.Scenes, "Scenes", LiveValueKind.Text, Description: "Scene names, comma separated."),
        new(ObsPoints.Streaming, "Streaming", LiveValueKind.Boolean, Description: "Set to start or stop streaming.", Writable: true),
        new(ObsPoints.Recording, "Recording", LiveValueKind.Boolean, Description: "Set to start or stop recording.", Writable: true),
        new(ObsPoints.StreamTime, "Stream time", LiveValueKind.Text, Description: "How long the stream has run (hh:mm:ss)."),
        new(ObsPoints.RecordTime, "Record time", LiveValueKind.Text, Description: "How long the recording has run (hh:mm:ss)."),
    ];

    private static readonly LiveActionInfo[] SupportedActions =
    [
        new(LiveActions.Set, "Set", "Switch scene, start/stop streaming or recording, mute an input, or connect.",
        [
            new LiveActionParameter(LiveActions.PointArgument, "scene, streaming, recording, connected or an audio input id.", Required: true),
            new LiveActionParameter(LiveActions.ValueArgument, "Scene name, or true/false.", Required: true),
        ]),
        new(LiveActions.Toggle, "Toggle", "Flip streaming, recording, connected or an audio input's mute.",
        [
            new LiveActionParameter(LiveActions.PointArgument, "streaming, recording, connected or an audio input id.", Required: true),
        ]),
        new(LiveActions.Refresh, "Refresh", "Read scene, outputs and mutes from OBS now."),
        new(ObsPoints.Request, "Request", "Send any obs-websocket request, e.g. SaveReplayBuffer.",
        [
            new LiveActionParameter(LiveActions.ValueArgument, "Request type, e.g. TriggerStudioModeTransition.", Required: true),
            new LiveActionParameter(ObsPoints.DataArgument, "Request data as a JSON object."),
        ]),
    ];

    private readonly SemaphoreSlim _connectLock = new(1, 1);
    private readonly object _sync = new();
    private Session? _session;
    private CancellationTokenSource? _reconnect;
    private ObsDataSourceOption _option = new();
    private List<ObsAudioInput> _inputs = new();
    private volatile bool _userDisconnected;

    public ObsDataSourceContext()
    {
        Hub.SetPoints(BasePoints);
        PublishConnected(false, "not connected");
    }

    public override IReadOnlyList<LiveActionInfo> Actions => SupportedActions;

    /// <summary>
    /// 오디오 입력 정의에서 빠진 것의 이유.
    /// </summary>
    public List<string> Problems { get; } = new();

    public override void OnStateChanged(DataSourceState state)
    {
        var option = state.CustomSettigns as ObsDataSourceOption ?? new ObsDataSourceOption();
        var reconnect = option.Host != _option.Host || option.Port != _option.Port || option.Password != _option.Password;
        _option = option;
        Hub.HistoryCapacity = Math.Clamp(option.HistoryLength, 2, 1_000);

        Problems.Clear();
        _inputs = ValidInputs(option.AudioInputs, Problems);
        foreach (var problem in Problems)
            Debug.WriteLine($"[Obs] {Name}: {problem}");
        Hub.SetPoints(BasePoints.Concat(_inputs.Select(input => new LivePointInfo(
            input.Id, $"{input.Input} muted", LiveValueKind.Boolean,
            Description: $"Mute of the OBS input '{input.Input}'.", Writable: true))));

        if (reconnect && IsConnected)
        {
            Disconnect("settings changed");
            if (IsLive)
                _ = ConnectAsync(CancellationToken.None);
        }
        else if (IsConnected)
        {
            _ = RefreshAsync(CancellationToken.None);
        }
    }

    /// <summary>
    /// 쓸 수 있는 오디오 입력만 (id 형식, 중복, 예약어, 빈 입력 이름 검사).
    /// </summary>
    public static List<ObsAudioInput> ValidInputs(IEnumerable<ObsAudioInput>? inputs, List<string> problems)
    {
        var seen = new HashSet<string>(ObsPoints.Reserved, StringComparer.Ordinal);
        var valid = new List<ObsAudioInput>();
        foreach (var input in inputs ?? [])
        {
            if (input == null)
                continue;
            if (!ObsProtocol.IsValidPointId(input.Id))
                problems.Add($"audio input id '{input.Id}' is invalid (start with a letter; letters, digits, _ - . only)");
            else if (string.IsNullOrWhiteSpace(input.Input))
                problems.Add($"audio input '{input.Id}' has no OBS input name");
            else if (!seen.Add(input.Id))
                problems.Add(ObsPoints.Reserved.Contains(input.Id) ? $"audio input id '{input.Id}' is reserved" : $"audio input id '{input.Id}' is used twice");
            else
                valid.Add(input);
        }
        return valid;
    }

    protected override void OnStartLive()
    {
        if (!_userDisconnected)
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
                return _session != null;
        }
    }

    protected override async Task<LiveActionResult> OnInvokeAsync(
        LiveActionInfo action, IReadOnlyDictionary<string, string> arguments, CancellationToken cancellationToken)
    {
        if (action.Id is LiveActions.Set or LiveActions.Toggle
            && arguments[LiveActions.PointArgument].Trim() == ObsPoints.Connected)
            return await SetConnectedAsync(action, arguments, cancellationToken);

        // 위젯이 구독하지 않는 동안 온 액션은 그 동안만 연결한다.
        var temporary = !IsConnected;
        if (temporary)
        {
            var error = await ConnectAsync(cancellationToken);
            if (error != null)
                return LiveActionResult.Fail(error);
        }
        try
        {
            return action.Id switch
            {
                LiveActions.Refresh => await RefreshAsync(cancellationToken),
                ObsPoints.Request => await SendRawAsync(arguments, cancellationToken),
                _ => await SetAsync(action.Id == LiveActions.Toggle, arguments, cancellationToken),
            };
        }
        catch (ObsRequestException exception)
        {
            return LiveActionResult.Fail(exception.Message);
        }
        finally
        {
            if (temporary && !IsLive)
                Disconnect("not connected");
        }
    }

    private async Task<LiveActionResult> SetAsync(
        bool toggle, IReadOnlyDictionary<string, string> arguments, CancellationToken cancellationToken)
    {
        var point = arguments[LiveActions.PointArgument].Trim();
        arguments.TryGetValue(LiveActions.ValueArgument, out var valueText);

        bool wanted = false;
        if (!toggle && point != ObsPoints.Scene && !LinkValues.TryParseBoolean(valueText, out wanted))
            return LiveActionResult.Fail($"'{valueText}' is not true/false");

        switch (point)
        {
            case ObsPoints.Scene:
                if (toggle)
                    return LiveActionResult.Fail("'scene' is text; use set with a scene name");
                var scene = valueText?.Trim() ?? "";
                await RequestAsync("SetCurrentProgramScene", new JsonObject { ["sceneName"] = scene }, cancellationToken);
                Hub.Publish(ObsPoints.Scene, LiveValue.FromText(scene));
                return LiveActionResult.Ok($"scene: {scene}");

            case ObsPoints.Streaming:
            case ObsPoints.Recording:
            {
                var noun = point == ObsPoints.Streaming ? "Stream" : "Record";
                if (toggle)
                {
                    var response = await RequestAsync($"Toggle{noun}", null, cancellationToken);
                    if (ObsProtocol.GetBoolean(response, "outputActive") is { } active)
                        Hub.Publish(point, LiveValue.FromBoolean(active));
                    return LiveActionResult.Ok($"{point}: toggled");
                }
                // 이미 그 상태면 OBS 가 오류로 답하므로 보내지 않는다.
                if (Hub.GetLatest(point) is { IsGood: true, Boolean: { } current } && current == wanted)
                    return LiveActionResult.Ok($"{point}: already {(wanted ? "on" : "off")}");
                await RequestAsync(wanted ? $"Start{noun}" : $"Stop{noun}", null, cancellationToken);
                Hub.Publish(point, LiveValue.FromBoolean(wanted));
                return LiveActionResult.Ok($"{point}: {(wanted ? "started" : "stopped")}");
            }
        }

        var input = _inputs.FirstOrDefault(i => i.Id == point);
        if (input == null)
        {
            var settable = new[] { ObsPoints.Scene, ObsPoints.Streaming, ObsPoints.Recording, ObsPoints.Connected }
                .Concat(_inputs.Select(i => i.Id));
            return LiveActionResult.Fail($"'{point}' can't be set. Settable: {string.Join(", ", settable)}");
        }

        if (toggle)
        {
            var response = await RequestAsync("ToggleInputMute", new JsonObject { ["inputName"] = input.Input }, cancellationToken);
            if (ObsProtocol.GetBoolean(response, "inputMuted") is { } muted)
                Hub.Publish(input.Id, LiveValue.FromBoolean(muted));
            return LiveActionResult.Ok($"{input.Id}: toggled");
        }
        await RequestAsync("SetInputMute", new JsonObject { ["inputName"] = input.Input, ["inputMuted"] = wanted }, cancellationToken);
        Hub.Publish(input.Id, LiveValue.FromBoolean(wanted));
        return LiveActionResult.Ok($"{input.Id}: {(wanted ? "muted" : "unmuted")}");
    }

    private async Task<LiveActionResult> SendRawAsync(IReadOnlyDictionary<string, string> arguments, CancellationToken cancellationToken)
    {
        JsonObject? data = null;
        if (arguments.TryGetValue(ObsPoints.DataArgument, out var dataText) && !string.IsNullOrWhiteSpace(dataText))
        {
            try
            {
                data = JsonNode.Parse(dataText) as JsonObject;
            }
            catch (System.Text.Json.JsonException)
            {
            }
            if (data == null)
                return LiveActionResult.Fail("'data' must be a JSON object");
        }
        var requestType = arguments[LiveActions.ValueArgument].Trim();
        var response = await RequestAsync(requestType, data, cancellationToken);
        var text = response.Count == 0 ? "" : response.ToJsonString();
        return LiveActionResult.Ok(text.Length > 200 ? $"{requestType}: {text[..200]}…" : $"{requestType}: {text}".TrimEnd(' ', ':'));
    }

    private async Task<LiveActionResult> SetConnectedAsync(
        LiveActionInfo action, IReadOnlyDictionary<string, string> arguments, CancellationToken cancellationToken)
    {
        bool wanted;
        if (action.Id == LiveActions.Toggle)
            wanted = !IsConnected;
        else if (!LinkValues.TryParseBoolean(arguments[LiveActions.ValueArgument], out wanted))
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

    /// <summary>
    /// 장면·방송·녹화·음소거를 한 번에 읽는다. 음소거 입력이 OBS 에 없으면 그 포인트만 실패 값.
    /// </summary>
    private async Task<LiveActionResult> RefreshAsync(CancellationToken cancellationToken)
    {
        try
        {
            var sceneList = await RequestAsync("GetSceneList", null, cancellationToken);
            PublishScenes(sceneList);
            var current = ObsProtocol.GetString(sceneList, "currentProgramSceneName");
            if (current != null)
                Hub.Publish(ObsPoints.Scene, LiveValue.FromText(current));
            await PollOutputsAsync(cancellationToken);

            foreach (var input in _inputs)
            {
                try
                {
                    var mute = await RequestAsync("GetInputMute", new JsonObject { ["inputName"] = input.Input }, cancellationToken);
                    Hub.Publish(input.Id, ObsProtocol.GetBoolean(mute, "inputMuted") is { } muted
                        ? LiveValue.FromBoolean(muted)
                        : LiveValue.Failed("no inputMuted in the answer"));
                }
                catch (ObsRequestException exception)
                {
                    Hub.Publish(input.Id, LiveValue.Failed(exception.Message));
                }
            }
            return LiveActionResult.Ok("refreshed");
        }
        catch (ObsRequestException exception)
        {
            return LiveActionResult.Fail(exception.Message);
        }
    }

    private async Task PollOutputsAsync(CancellationToken cancellationToken)
    {
        var stream = await RequestAsync("GetStreamStatus", null, cancellationToken);
        var record = await RequestAsync("GetRecordStatus", null, cancellationToken);
        var time = DateTimeOffset.Now;
        var updates = new List<LivePointUpdate>();
        if (ObsProtocol.GetBoolean(stream, "outputActive") is { } streaming)
            updates.Add(new(ObsPoints.Streaming, LiveValue.FromBoolean(streaming, time)));
        updates.Add(new(ObsPoints.StreamTime, LiveValue.FromText(ObsProtocol.FormatTimecode(ObsProtocol.GetString(stream, "outputTimecode")), time)));
        if (ObsProtocol.GetBoolean(record, "outputActive") is { } recording)
            updates.Add(new(ObsPoints.Recording, LiveValue.FromBoolean(recording, time)));
        updates.Add(new(ObsPoints.RecordTime, LiveValue.FromText(ObsProtocol.FormatTimecode(ObsProtocol.GetString(record, "outputTimecode")), time)));
        Hub.Publish(updates);
    }

    private void PublishScenes(JsonObject data)
    {
        if (data["scenes"] is not JsonArray scenes)
            return;
        var names = scenes.Select(s => ObsProtocol.GetString(s, "sceneName")).OfType<string>();
        Hub.Publish(ObsPoints.Scenes, LiveValue.FromText(string.Join(", ", names)));
    }

    private void HandleEvent(JsonObject data)
    {
        var eventData = data["eventData"] as JsonObject;
        switch (ObsProtocol.GetString(data, "eventType"))
        {
            case "CurrentProgramSceneChanged":
                if (ObsProtocol.GetString(eventData, "sceneName") is { } scene)
                    Hub.Publish(ObsPoints.Scene, LiveValue.FromText(scene));
                break;
            case "SceneListChanged":
                if (eventData != null)
                    PublishScenes(eventData);
                break;
            case "StreamStateChanged":
                if (ObsProtocol.GetBoolean(eventData, "outputActive") is { } streaming)
                    Hub.Publish(ObsPoints.Streaming, LiveValue.FromBoolean(streaming));
                break;
            case "RecordStateChanged":
                if (ObsProtocol.GetBoolean(eventData, "outputActive") is { } recording)
                    Hub.Publish(ObsPoints.Recording, LiveValue.FromBoolean(recording));
                break;
            case "InputMuteStateChanged":
                var name = ObsProtocol.GetString(eventData, "inputName");
                if (ObsProtocol.GetBoolean(eventData, "inputMuted") is { } muted)
                {
                    foreach (var input in _inputs.Where(i => i.Input == name))
                        Hub.Publish(input.Id, LiveValue.FromBoolean(muted));
                }
                break;
            case "ExitStarted":
                CurrentSession()?.Close("OBS is closing");
                break;
        }
    }

    /// <summary>
    /// 연결한다. 이미 연결돼 있으면 그대로. 실패하면 이유.
    /// </summary>
    private async Task<string?> ConnectAsync(CancellationToken cancellationToken)
    {
        await _connectLock.WaitAsync(cancellationToken);
        try
        {
            if (IsConnected)
                return null;
            var option = _option;
            if (string.IsNullOrWhiteSpace(option.Host) || option.Port is < ObsDataSourceOption.MinimumPort or > ObsDataSourceOption.MaximumPort)
                return Fail("set host and port");

            var target = $"ws://{option.Host.Trim()}:{option.Port.ToString(CultureInfo.InvariantCulture)}";
            PublishConnected(false, $"connecting to {target}");
            var socket = new ClientWebSocket();
            socket.Options.AddSubProtocol(ObsProtocol.SubProtocol);
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(TimeSpan.FromSeconds(Math.Clamp(option.ConnectTimeoutSeconds, 1, 120)));
            try
            {
                await socket.ConnectAsync(new Uri(target), timeout.Token);
                var hello = await ReceiveAsync(socket, timeout.Token);
                if (hello == null || !ObsProtocol.TryParse(hello, out var op, out var helloData) || op != ObsProtocol.Hello)
                    return Close(socket, $"{target} is not obs-websocket 5");

                var identify = ObsProtocol.BuildIdentify(helloData, option.Password, out var authError);
                if (identify == null)
                    return Close(socket, authError!);
                await SendAsync(socket, identify.ToJsonString(), timeout.Token);

                var identified = await ReceiveAsync(socket, timeout.Token);
                if (identified == null)
                {
                    return Close(socket, socket.CloseStatus == (WebSocketCloseStatus)ObsProtocol.AuthenticationFailedCloseCode
                        ? "OBS refused the password"
                        : $"OBS closed the connection ({socket.CloseStatusDescription ?? socket.CloseStatus?.ToString() ?? "no reason"})");
                }
                if (!ObsProtocol.TryParse(identified, out op, out _) || op != ObsProtocol.Identified)
                    return Close(socket, "OBS did not accept the connection");

                var version = ObsProtocol.GetString(helloData, "obsWebSocketVersion");
                var session = new Session(this, socket);
                lock (_sync)
                    _session = session;
                PublishConnected(true, version == null ? $"connected to {target}" : $"connected to {target} (obs-websocket {version})");
                session.Start(Math.Clamp(option.PollSeconds, 0, 3_600));
                _ = RefreshAsync(session.Closed);
                return null;
            }
            catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
            {
                return Close(socket, $"{target}: no answer (is OBS running with its WebSocket server on?)");
            }
            catch (WebSocketException exception)
            {
                return Close(socket, $"{target}: {exception.Message}");
            }
            catch (Exception exception) when (exception is System.Net.Sockets.SocketException or System.Net.Http.HttpRequestException)
            {
                return Close(socket, $"{target}: {exception.Message}");
            }
        }
        finally
        {
            _connectLock.Release();
        }

        string Fail(string error)
        {
            PublishConnected(false, error);
            return error;
        }

        string Close(ClientWebSocket socket, string error)
        {
            socket.Abort();
            socket.Dispose();
            ScheduleReconnect();
            return Fail(error);
        }
    }

    private Session? CurrentSession()
    {
        lock (_sync)
            return _session;
    }

    private async Task<JsonObject> RequestAsync(string requestType, JsonObject? data, CancellationToken cancellationToken)
    {
        var session = CurrentSession() ?? throw new ObsRequestException("not connected to OBS");
        return await session.RequestAsync(requestType, data, cancellationToken);
    }

    private void Disconnect(string status)
    {
        Session? session;
        lock (_sync)
        {
            session = _session;
            _session = null;
        }
        session?.Dispose();
        PublishConnected(false, status);
    }

    /// <summary>
    /// 세션이 스스로 끝났을 때 (OBS 종료, 네트워크 끊김).
    /// </summary>
    private void Lost(Session session, string reason)
    {
        lock (_sync)
        {
            if (_session != session)
                return;
            _session = null;
        }
        session.Dispose();
        PublishConnected(false, reason);
        ScheduleReconnect();
    }

    private void ScheduleReconnect()
    {
        var seconds = _option.ReconnectSeconds;
        if (seconds <= 0 || _userDisconnected || !IsLive)
            return;
        CancelReconnect();
        var cancel = new CancellationTokenSource();
        lock (_sync)
            _reconnect = cancel;
        _ = Task.Run(async () =>
        {
            try
            {
                await Task.Delay(TimeSpan.FromSeconds(Math.Min(seconds, 3_600)), cancel.Token);
                if (IsLive && !_userDisconnected)
                    await ConnectAsync(cancel.Token);
            }
            catch (OperationCanceledException)
            {
            }
        });
    }

    private void CancelReconnect()
    {
        CancellationTokenSource? cancel;
        lock (_sync)
        {
            cancel = _reconnect;
            _reconnect = null;
        }
        cancel?.Cancel();
        cancel?.Dispose();
    }

    private void PublishConnected(bool connected, string status)
    {
        var time = DateTimeOffset.Now;
        Hub.Publish(
        [
            new LivePointUpdate(ObsPoints.Connected, LiveValue.FromBoolean(connected, time)),
            new LivePointUpdate(ObsPoints.Status, LiveValue.FromText(status, time)),
        ]);
    }

    private static async Task SendAsync(WebSocket socket, string text, CancellationToken cancellationToken)
        => await socket.SendAsync(Encoding.UTF8.GetBytes(text), WebSocketMessageType.Text, true, cancellationToken);

    /// <summary>
    /// 글자 메시지 하나. 상대가 닫으면 null.
    /// </summary>
    private static async Task<string?> ReceiveAsync(WebSocket socket, CancellationToken cancellationToken)
    {
        var buffer = new byte[16 * 1024];
        using var message = new MemoryStream();
        while (true)
        {
            var result = await socket.ReceiveAsync(buffer, cancellationToken);
            if (result.MessageType == WebSocketMessageType.Close)
                return null;
            message.Write(buffer, 0, result.Count);
            if (message.Length > MaximumMessageBytes)
                throw new WebSocketException("message too large");
            if (result.EndOfMessage)
                return Encoding.UTF8.GetString(message.GetBuffer(), 0, (int)message.Length);
        }
    }

    private sealed class ObsRequestException(string message) : Exception(message);

    /// <summary>
    /// 연결 하나: 받기 루프, 요청-응답 짝짓기, 시간 묻기.
    /// </summary>
    private sealed class Session(ObsDataSourceContext owner, ClientWebSocket socket) : IDisposable
    {
        private readonly CancellationTokenSource _closed = new();
        private readonly SemaphoreSlim _sendLock = new(1, 1);
        private readonly ConcurrentDictionary<string, TaskCompletionSource<JsonObject>> _pending = new();
        private int _nextId;

        public CancellationToken Closed => _closed.Token;

        public void Start(int pollSeconds)
        {
            _ = ReceiveLoopAsync();
            if (pollSeconds > 0)
                _ = PollLoopAsync(pollSeconds);
        }

        public async Task<JsonObject> RequestAsync(string requestType, JsonObject? data, CancellationToken cancellationToken)
        {
            var id = Interlocked.Increment(ref _nextId).ToString(CultureInfo.InvariantCulture);
            var answer = new TaskCompletionSource<JsonObject>(TaskCreationOptions.RunContinuationsAsynchronously);
            _pending[id] = answer;
            try
            {
                using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, _closed.Token);
                linked.CancelAfter(RequestTimeout);
                await _sendLock.WaitAsync(linked.Token);
                try
                {
                    await SendAsync(socket, ObsProtocol.BuildRequest(requestType, id, data).ToJsonString(), linked.Token);
                }
                finally
                {
                    _sendLock.Release();
                }

                JsonObject response;
                try
                {
                    response = await answer.Task.WaitAsync(linked.Token);
                }
                catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
                {
                    throw new ObsRequestException(_closed.IsCancellationRequested
                        ? "connection to OBS closed"
                        : $"{requestType}: OBS did not answer");
                }
                if (!ObsProtocol.IsSuccess(response, out var error))
                    throw new ObsRequestException(error!);
                return response["responseData"] as JsonObject ?? new JsonObject();
            }
            catch (WebSocketException exception)
            {
                throw new ObsRequestException($"{requestType}: {exception.Message}");
            }
            finally
            {
                _pending.TryRemove(id, out _);
            }
        }

        public void Close(string reason)
        {
            _ = Task.Run(() => owner.Lost(this, reason));
        }

        private async Task ReceiveLoopAsync()
        {
            var reason = "connection to OBS lost";
            try
            {
                while (!_closed.IsCancellationRequested)
                {
                    var text = await ReceiveAsync(socket, _closed.Token);
                    if (text == null)
                    {
                        reason = "OBS closed the connection";
                        break;
                    }
                    if (!ObsProtocol.TryParse(text, out var op, out var data))
                        continue;
                    if (op == ObsProtocol.Event)
                        owner.HandleEvent(data);
                    else if (op == ObsProtocol.RequestResponse
                             && ObsProtocol.GetString(data, "requestId") is { } id
                             && _pending.TryGetValue(id, out var answer))
                        answer.TrySetResult(data);
                }
            }
            catch (OperationCanceledException)
            {
                return;
            }
            catch (Exception exception) when (exception is WebSocketException or IOException or ObjectDisposedException)
            {
                reason = $"connection to OBS lost: {exception.Message}";
            }
            if (!_closed.IsCancellationRequested)
                owner.Lost(this, reason);
        }

        private async Task PollLoopAsync(int seconds)
        {
            try
            {
                while (!_closed.IsCancellationRequested)
                {
                    await Task.Delay(TimeSpan.FromSeconds(seconds), _closed.Token);
                    try
                    {
                        await owner.PollOutputsAsync(_closed.Token);
                    }
                    catch (ObsRequestException exception)
                    {
                        Debug.WriteLine($"[Obs] poll: {exception.Message}");
                    }
                }
            }
            catch (OperationCanceledException)
            {
            }
        }

        public void Dispose()
        {
            if (_closed.IsCancellationRequested)
                return;
            // 받기를 멈추면(취소) 소켓이 끊기므로 닫는다는 인사를 먼저 보낸다.
            try
            {
                if (socket.State == WebSocketState.Open)
                    socket.CloseOutputAsync(WebSocketCloseStatus.NormalClosure, "bye", CancellationToken.None).Wait(500);
            }
            catch (Exception exception) when (exception is WebSocketException or AggregateException or ObjectDisposedException
                                                  or InvalidOperationException)
            {
            }
            _closed.Cancel();
            foreach (var pending in _pending.Values)
                pending.TrySetCanceled();
            socket.Dispose();
        }
    }
}
