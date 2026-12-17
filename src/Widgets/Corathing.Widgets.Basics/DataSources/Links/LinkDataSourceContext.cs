using System.Diagnostics;
using System.IO;

using Corathing.Contracts.Bases;
using Corathing.Contracts.DataContexts;
using Corathing.Contracts.Live;

namespace Corathing.Widgets.Basics.DataSources.Links;

// Windows/WPF 에 의존하지 않는다 (테스트 프로젝트가 이 파일을 링크해서 소켓으로 검증).

/// <summary>
/// 포인트·액션 이름. 소켓과 시리얼이 같은 이름을 쓴다.
/// </summary>
public static class LinkPoints
{
    public const string Connected = "connected";
    public const string Received = "received";
    public const string Sent = "sent";
    public const string Status = "status";

    public const string Send = "send";

    public static readonly IReadOnlyCollection<string> Reserved = [Connected, Received, Sent, Status];
}

/// <summary>
/// 바이트 스트림으로 장치·서버와 주고받는 실시간 데이터소스의 공통 동작.
/// 하위 클래스는 연결을 여는 방법만 정한다.
/// <para>
/// 포인트: <c>connected</c> (참거짓, 쓸 수 있음: set/toggle 로 연결·끊기), <c>received</c> (마지막으로 받은 메시지),
/// <c>sent</c> (마지막으로 보낸 메시지), <c>status</c> (연결 상태나 마지막 오류), 그리고 옵션 <c>points</c> 의 장치 포인트.
/// 액션: <c>send</c> (value), <c>set</c> (point, value), <c>toggle</c> (point), <c>refresh</c> (장치 포인트의 query 를 지금 보냄).
/// </para>
/// <list type="bullet">
/// <item>구독하는 위젯이 있는 동안만 연결해 둔다(<c>autoConnect</c>). 구독자 없이 send/set 이 오면 그 메시지만 보내고 끊는다.</item>
/// <item>장치 포인트를 set 하면 글자 틀로 만든 명령을 보낸다. <c>read</c> 가 없으면 보낸 값을 그대로 믿고 내놓고,
/// <c>query</c> 가 있으면 바로 다시 물어서 확인한다.</item>
/// </list>
/// </summary>
public abstract class LinkDataSourceContext<TOption> : LiveDataSourceContext
    where TOption : LinkDataSourceOption, new()
{
    private static readonly LivePointInfo[] LinkPointInfos =
    [
        new(LinkPoints.Connected, "Connected", LiveValueKind.Boolean, Description: "Set or toggle to connect or disconnect.", Writable: true),
        new(LinkPoints.Received, "Received", LiveValueKind.Text, Description: "Last message received."),
        new(LinkPoints.Sent, "Sent", LiveValueKind.Text, Description: "Last message sent."),
        new(LinkPoints.Status, "Status", LiveValueKind.Text, Description: "Connection state or last error."),
    ];

    private static readonly LiveActionInfo[] SupportedActions =
    [
        new(LinkPoints.Send, "Send", "Send a message.",
        [
            new LiveActionParameter(LiveActions.ValueArgument, "Text, or hex bytes when the format is Hex.", Required: true),
        ]),
        new(LiveActions.Set, "Set", "Connect/disconnect ('connected') or set a device point.",
        [
            new LiveActionParameter(LiveActions.PointArgument, "'connected' or a device point id.", Required: true),
            new LiveActionParameter(LiveActions.ValueArgument, "New value.", Required: true),
        ]),
        new(LiveActions.Toggle, "Toggle", "Flip 'connected' or a true/false device point.",
        [
            new LiveActionParameter(LiveActions.PointArgument, "'connected' or a device point id.", Required: true),
        ]),
        new(LiveActions.Refresh, "Refresh", "Send the queries of the device points now."),
    ];

    private readonly SemaphoreSlim _connectLock = new(1, 1);
    private readonly object _sync = new();
    private ILinkConnection? _connection;
    private CancellationTokenSource? _reconnect;
    private CancellationTokenSource? _poll;
    private DevicePointMap _devicePoints = new([], LinkPoints.Reserved);

    /// <summary>
    /// 사용자가 끊었음. 다시 연결하지 않고, 위젯이 새로 구독해도 자동으로 붙지 않는다 (토글로 다시 켤 때까지).
    /// </summary>
    private volatile bool _userDisconnected;

    protected LinkDataSourceContext()
    {
        Hub.SetPoints(LinkPointInfos);
        PublishConnected(false, "not connected");
    }

    protected TOption Option { get; private set; } = new();

    public override IReadOnlyList<LiveActionInfo> Actions => SupportedActions;

    /// <summary>
    /// 장치 포인트 정의에서 빠진 것의 이유. 설정 화면에 보여준다.
    /// </summary>
    public IReadOnlyList<string> Problems => _devicePoints.Problems;

    /// <summary>
    /// 연결할 수 없는 옵션이면 이유 (예: "set host and port"). 연결할 수 있으면 null.
    /// </summary>
    protected abstract string? Validate(TOption option);

    /// <summary>
    /// 연결 대상 설명 (예: "tcp://10.0.0.5:4000", "COM3 9600").
    /// </summary>
    protected abstract string Describe(TOption option);

    /// <summary>
    /// 이 값이 바뀌면 연결을 다시 맺는다. 형식·줄 끝은 기반 클래스가 따로 본다.
    /// </summary>
    protected virtual string ConnectionKey(TOption option) => Describe(option);

    /// <summary>
    /// 받은 바이트가 이어진 스트림인가 (줄 끝으로 나눔). UDP 처럼 덩어리 하나가 메시지면 false.
    /// </summary>
    protected virtual bool IsStream(TOption option) => true;

    protected abstract Task<ILinkConnection> OpenAsync(TOption option, CancellationToken cancellationToken);

    public override void OnStateChanged(DataSourceState state)
    {
        var option = state.CustomSettigns as TOption ?? new TOption();
        var reconnect = ConnectionKey(option) != ConnectionKey(Option)
            || option.LineEnding != Option.LineEnding || option.Format != Option.Format;
        Option = option;
        Hub.HistoryCapacity = Math.Clamp(option.HistoryLength, 2, 1_000);

        _devicePoints = new DevicePointMap(option.Format == LinkPayloadFormat.Text ? option.Points : [], LinkPoints.Reserved);
        if (option.Format != LinkPayloadFormat.Text && option.Points.Count > 0)
            _devicePoints.Problems.Add("device points need the Text format");
        foreach (var problem in _devicePoints.Problems)
            Debug.WriteLine($"[{GetType().Name}] {Name}: {problem}");
        Hub.SetPoints(LinkPointInfos.Concat(_devicePoints.ToPoints()));

        if (reconnect && IsConnected)
        {
            Disconnect("settings changed");
            if (IsLive && Option.AutoConnect)
                _ = ConnectAsync(CancellationToken.None);
        }
        else if (IsConnected)
        {
            RestartPolling();
        }
    }

    protected override void OnStartLive()
    {
        if (Option.AutoConnect && !_userDisconnected)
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

    protected bool IsConnected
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
        switch (action.Id)
        {
            case LinkPoints.Send:
                return await SendTextAsync(arguments[LiveActions.ValueArgument], cancellationToken);
            case LiveActions.Refresh:
                return await QueryAsync(cancellationToken);
        }

        var point = arguments[LiveActions.PointArgument].Trim();
        if (point == LinkPoints.Connected)
            return await SetConnectedAsync(action, arguments, cancellationToken);

        var definition = _devicePoints.Find(point);
        if (definition == null)
        {
            var writable = _devicePoints.Definitions.Where(d => !string.IsNullOrEmpty(d.Set)).Select(d => d.Id);
            return LiveActionResult.Fail($"'{point}' can't be set. Settable: {string.Join(", ", writable.Prepend(LinkPoints.Connected))}");
        }

        string? valueText;
        if (action.Id == LiveActions.Toggle)
        {
            if (definition.Kind != LiveValueKind.Boolean)
                return LiveActionResult.Fail($"'{point}' is a {definition.Kind} point; toggle needs Boolean");
            if (Hub.GetLatest(point) is not { IsGood: true, Boolean: { } current })
                return LiveActionResult.Fail($"'{point}' value is unknown yet; use set");
            valueText = current ? "false" : "true";
        }
        else
        {
            valueText = arguments[LiveActions.ValueArgument];
        }

        if (!DevicePointMap.TryFormatSet(definition, valueText, out var message, out var value, out var error))
            return LiveActionResult.Fail(error!);

        var result = await SendTextAsync(message, cancellationToken,
            afterSend: () =>
            {
                // 장치가 답하지 않는 포인트는 보낸 값을 그대로 믿는다. 답하는 포인트는 물어서 확인한다.
                if (string.IsNullOrEmpty(definition.Read))
                    Hub.Publish(definition.Id, value with { Time = DateTimeOffset.Now });
                else if (!string.IsNullOrEmpty(definition.Query))
                    return SendBytesAsync(LinkPayload.Encode(definition.Query, Option.Format, Option.LineEnding), cancellationToken);
                return Task.CompletedTask;
            });
        return result.Success ? LiveActionResult.Ok($"{point}: {message}") : result;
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

    private async Task<LiveActionResult> QueryAsync(CancellationToken cancellationToken)
    {
        var queries = _devicePoints.Queries.ToList();
        if (queries.Count == 0)
            return LiveActionResult.Ok("no device point has a query");
        foreach (var query in queries)
        {
            var result = await SendTextAsync(query, cancellationToken, publishSent: false);
            if (!result.Success)
                return result;
        }
        return LiveActionResult.Ok($"sent {queries.Count} queries");
    }

    private async Task<LiveActionResult> SendTextAsync(string text, CancellationToken cancellationToken,
        Func<Task>? afterSend = null, bool publishSent = true)
    {
        byte[] bytes;
        try
        {
            bytes = LinkPayload.Encode(text, Option.Format, Option.LineEnding);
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

        try
        {
            await SendBytesAsync(bytes, cancellationToken);
            if (publishSent)
                Hub.Publish(LinkPoints.Sent, LiveValue.FromText(text));
            if (afterSend != null)
                await afterSend();
            return LiveActionResult.Ok($"sent {bytes.Length} bytes");
        }
        catch (Exception ex) when (IsConnectionError(ex))
        {
            return LiveActionResult.Fail(ex.Message);
        }
        finally
        {
            if (temporary && !IsLive)
                Disconnect("not connected");
        }
    }

    private async Task SendBytesAsync(byte[] bytes, CancellationToken cancellationToken)
    {
        ILinkConnection? connection;
        lock (_sync)
            connection = _connection;
        if (connection == null)
            throw new InvalidOperationException("not connected");
        try
        {
            await connection.SendAsync(bytes, cancellationToken);
        }
        catch (Exception ex) when (IsConnectionError(ex) && ex is not OperationCanceledException)
        {
            Lost(connection, ex.Message);
            throw;
        }
    }

    /// <summary>
    /// 연결한다. 이미 연결돼 있으면 그대로. 실패하면 이유를, 성공하면 null.
    /// </summary>
    protected async Task<string?> ConnectAsync(CancellationToken cancellationToken)
    {
        await _connectLock.WaitAsync(cancellationToken);
        try
        {
            if (IsConnected)
                return null;

            var option = Option;
            var invalid = Validate(option);
            if (invalid != null)
            {
                PublishConnected(false, invalid);
                return invalid;
            }

            var target = Describe(option);
            PublishConnected(false, $"connecting to {target}");
            try
            {
                using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                timeout.CancelAfter(TimeSpan.FromSeconds(Math.Clamp(option.ConnectTimeoutSeconds, 1, 60)));
                var connection = await OpenAsync(option, timeout.Token);
                lock (_sync)
                    _connection = connection;
                PublishConnected(true, $"connected to {target}");
                _ = ReceiveLoopAsync(connection, option);
                RestartPolling();
                return null;
            }
            catch (Exception ex) when (IsConnectionError(ex) || ex is ArgumentException)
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

    private async Task ReceiveLoopAsync(ILinkConnection connection, TOption option)
    {
        // 줄로 나누는 건 이어진 스트림의 글자일 때만. 데이터그램은 하나가 메시지이고, Hex(바이너리)는 줄 끝 바이트가 데이터일 수 있다.
        var framer = new LinkFramer(IsStream(option) && option.Format == LinkPayloadFormat.Text
            ? option.LineEnding : LinkLineEnding.None);
        var devicePoints = _devicePoints;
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
                if (messages.Count == 0)
                    continue;

                if (!ReferenceEquals(devicePoints, _devicePoints))
                    devicePoints = _devicePoints;
                var now = DateTimeOffset.Now;
                var updates = new List<LivePointUpdate>();
                foreach (var message in messages)
                {
                    var text = LinkPayload.Decode(message, option.Format);
                    updates.Add(new(LinkPoints.Received, LiveValue.FromText(text, now)));
                    updates.AddRange(devicePoints.Match(text, now));
                }
                Hub.Publish(updates);
            }
        }
        catch (Exception ex) when (IsConnectionError(ex))
        {
            Lost(connection, ex.Message);
        }
    }

    private void RestartPolling()
    {
        _poll?.Cancel();
        _poll = null;
        if (!_devicePoints.Queries.Any())
            return;

        var cts = new CancellationTokenSource();
        _poll = cts;
        var seconds = Option.PollSeconds;
        _ = Task.Run(async () =>
        {
            try
            {
                // 연결 직후 한 번, 그 뒤로 주기마다.
                while (!cts.IsCancellationRequested && IsConnected)
                {
                    foreach (var query in _devicePoints.Queries)
                        await SendBytesAsync(LinkPayload.Encode(query, Option.Format, Option.LineEnding), cts.Token);
                    if (seconds <= 0)
                        return;
                    await Task.Delay(TimeSpan.FromSeconds(Math.Clamp(seconds, 1, 3_600)), cts.Token);
                }
            }
            catch (Exception ex) when (IsConnectionError(ex))
            {
                // 연결이 끊기면 Lost 가 처리하고, 다시 연결되면 새로 시작한다.
            }
        });
    }

    /// <summary>
    /// 연결이 저절로 끊김. 이미 다른 연결로 바뀌었거나 우리가 끊은 거면 무시.
    /// </summary>
    private void Lost(ILinkConnection connection, string reason)
    {
        lock (_sync)
        {
            if (!ReferenceEquals(_connection, connection))
                return;
            _connection = null;
        }
        _poll?.Cancel();
        connection.Dispose();
        Debug.WriteLine($"[{GetType().Name}] {Name}: {reason}");
        PublishConnected(false, reason);
        ScheduleReconnect();
    }

    private void Disconnect(string status)
    {
        ILinkConnection? connection;
        lock (_sync)
        {
            connection = _connection;
            _connection = null;
        }
        _poll?.Cancel();
        connection?.Dispose();
        PublishConnected(false, status);
    }

    private void ScheduleReconnect()
    {
        var seconds = Option.ReconnectSeconds;
        if (seconds <= 0 || !IsLive || !Option.AutoConnect || _userDisconnected)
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
            new LivePointUpdate(LinkPoints.Connected, LiveValue.FromBoolean(connected, now)),
            new LivePointUpdate(LinkPoints.Status, LiveValue.FromText(status, now)),
        ]);
    }

    private static bool IsConnectionError(Exception ex)
        => ex is IOException or ObjectDisposedException or OperationCanceledException or InvalidOperationException
            or UnauthorizedAccessException or System.Net.Sockets.SocketException or TimeoutException;
}
