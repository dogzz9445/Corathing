using System.Diagnostics;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;

using Corathing.Contracts.Attributes;
using Corathing.Contracts.Bases;
using Corathing.Contracts.DataContexts;
using Corathing.Contracts.Live;
using Corathing.Contracts.Services;
using Corathing.Widgets.Basics.DataSources.Links;

namespace Corathing.Widgets.Basics.DataSources.HttpDevices;

// Windows/WPF 에 의존하지 않는다 (테스트 프로젝트가 이 파일을 링크해서 루프백 HTTP 서버로 검증).

/// <summary>
/// 포인트·액션 이름.
/// </summary>
public static class HttpDevicePoints
{
    public const string Online = "online";
    public const string Status = "status";
    public const string Response = "response";

    public const string Send = "send";

    public static readonly IReadOnlyCollection<string> Reserved = [Online, Status, Response];
}

/// <summary>
/// 집 안 IoT 기기처럼 HTTP 로 조작하는 장치를 포인트로 다룬다 (Shelly, Tasmota, Home Assistant REST 등).
/// 장치 포인트는 소켓·시리얼과 같은 정의(<see cref="DevicePointDefinition"/>)를 쓰되, set·query 가 요청 줄이고
/// read 는 응답 본문에서 값을 찾는 정규식이다.
/// <para>
/// 포인트: <c>online</c> (마지막 요청에 장치가 답했나), <c>status</c> (HTTP 상태나 오류), <c>response</c> (마지막 응답 본문),
/// 그리고 옵션 <c>points</c> 의 장치 포인트.
/// 액션: <c>send</c> (value: 요청 줄), <c>set</c> (point, value), <c>toggle</c> (point), <c>refresh</c> (query 를 지금 보냄).
/// </para>
/// <list type="bullet">
/// <item>구독하는 위젯이 있는 동안 query 를 <c>pollSeconds</c> 마다 보낸다. 같은 query 는 한 번만.</item>
/// <item>set 응답에도 read 를 맞춰 본다. read 가 없으면 보낸 값을 그대로 믿고, query 가 있으면 다시 물어 확인한다.</item>
/// </list>
/// </summary>
[EntryCoraDataSource(
    dataSourceType: typeof(HttpDeviceDataSourceContext),
    optionType: typeof(HttpDeviceDataSourceOption),
    settingsContextType: typeof(HttpDeviceDataSourceOptionContext),
    name: "HTTP device",
    description: "Reads and controls a device through HTTP requests (smart plugs, lights, Home Assistant).",
    defaultTitle: "HTTP device"
)]
[EntryCoraDataSourceDefaultTitle(ApplicationLanguage.en_US, "HTTP device")]
[EntryCoraDataSourceDefaultTitle(ApplicationLanguage.ko_KR, "HTTP 장치")]
[EntryCoraDataSourceName(ApplicationLanguage.en_US, "HTTP device")]
[EntryCoraDataSourceName(ApplicationLanguage.ko_KR, "HTTP 장치")]
[EntryCoraDataSourceDescription(ApplicationLanguage.en_US, "Reads and controls a device through HTTP requests (smart plugs, lights, Home Assistant).")]
[EntryCoraDataSourceDescription(ApplicationLanguage.ko_KR, "HTTP 요청으로 장치를 읽고 조작합니다 (스마트 플러그, 조명, Home Assistant).")]
public class HttpDeviceDataSourceContext : LiveDataSourceContext
{
    /// <summary>
    /// <c>response</c> 포인트에 남길 최대 글자 수.
    /// </summary>
    public const int MaximumResponseLength = 4_000;

    private static readonly HttpClient Http = new(new SocketsHttpHandler
    {
        PooledConnectionLifetime = TimeSpan.FromMinutes(5),
    })
    {
        Timeout = Timeout.InfiniteTimeSpan,
    };

    private static readonly LivePointInfo[] BasePoints =
    [
        new(HttpDevicePoints.Online, "Online", LiveValueKind.Boolean, Description: "The device answered the last request."),
        new(HttpDevicePoints.Status, "Status", LiveValueKind.Text, Description: "HTTP status of the last request, or its error."),
        new(HttpDevicePoints.Response, "Response", LiveValueKind.Text, Description: "Body of the last response."),
    ];

    private static readonly LiveActionInfo[] SupportedActions =
    [
        new(HttpDevicePoints.Send, "Send", "Send a request line: [METHOD] path-or-URL [body].",
        [
            new LiveActionParameter(LiveActions.ValueArgument, "Request line, e.g. 'POST /rpc/Switch.Toggle?id=0'.", Required: true),
        ]),
        new(LiveActions.Set, "Set", "Set a device point.",
        [
            new LiveActionParameter(LiveActions.PointArgument, "Device point id.", Required: true),
            new LiveActionParameter(LiveActions.ValueArgument, "New value.", Required: true),
        ]),
        new(LiveActions.Toggle, "Toggle", "Flip a true/false device point.",
        [
            new LiveActionParameter(LiveActions.PointArgument, "Device point id.", Required: true),
        ]),
        new(LiveActions.Refresh, "Refresh", "Send the queries of the device points now."),
    ];

    private readonly SemaphoreSlim _requestLock = new(1, 1);
    private HttpDeviceDataSourceOption _option = new();
    private DevicePointMap _devicePoints = new([], HttpDevicePoints.Reserved);
    private CancellationTokenSource? _poll;

    public HttpDeviceDataSourceContext()
    {
        Hub.SetPoints(BasePoints);
    }

    public override IReadOnlyList<LiveActionInfo> Actions => SupportedActions;

    /// <summary>
    /// 장치 포인트 정의에서 빠진 것의 이유.
    /// </summary>
    public IReadOnlyList<string> Problems => _devicePoints.Problems;

    public override void OnStateChanged(DataSourceState state)
    {
        _option = state.CustomSettigns as HttpDeviceDataSourceOption ?? new HttpDeviceDataSourceOption();
        Hub.HistoryCapacity = Math.Clamp(_option.HistoryLength, 2, 1_000);
        _devicePoints = new DevicePointMap(_option.Points, HttpDevicePoints.Reserved);
        foreach (var definition in _devicePoints.Definitions)
        {
            if (!string.IsNullOrEmpty(definition.Set) && !HttpDeviceRequest.TryParse(definition.Set, out _, out var error))
                _devicePoints.Problems.Add($"point '{definition.Id}': set {error}");
            if (!string.IsNullOrEmpty(definition.Query) && !HttpDeviceRequest.TryParse(definition.Query, out _, out error))
                _devicePoints.Problems.Add($"point '{definition.Id}': query {error}");
        }
        foreach (var problem in _devicePoints.Problems)
            Debug.WriteLine($"[HttpDevice] {Name}: {problem}");
        Hub.SetPoints(BasePoints.Concat(_devicePoints.ToPoints()));

        if (IsLive)
            StartPolling();
    }

    protected override void OnStartLive() => StartPolling();

    protected override void OnStopLive() => StopPolling();

    public override void OnDestroy()
    {
        base.OnDestroy();
        StopPolling();
    }

    protected override async Task<LiveActionResult> OnInvokeAsync(
        LiveActionInfo action, IReadOnlyDictionary<string, string> arguments, CancellationToken cancellationToken)
    {
        switch (action.Id)
        {
            case HttpDevicePoints.Send:
            {
                if (!HttpDeviceRequest.TryParse(arguments[LiveActions.ValueArgument], out var request, out var error))
                    return LiveActionResult.Fail(error!);
                var sent = await RequestAsync(request, [], cancellationToken);
                return sent.Ok ? LiveActionResult.Ok(sent.Message) : LiveActionResult.Fail(sent.Message);
            }
            case LiveActions.Refresh:
                return await QueryAllAsync(cancellationToken);
        }

        var point = arguments[LiveActions.PointArgument].Trim();
        var definition = _devicePoints.Find(point);
        if (definition == null || string.IsNullOrEmpty(definition.Set))
        {
            var writable = _devicePoints.Definitions.Where(d => !string.IsNullOrEmpty(d.Set)).Select(d => d.Id).ToList();
            return LiveActionResult.Fail(writable.Count == 0
                ? $"'{point}' can't be set: no device point has a set request"
                : $"'{point}' can't be set. Settable: {string.Join(", ", writable)}");
        }

        string valueText;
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

        if (!DevicePointMap.TryFormatValue(definition, valueText, out var inserted, out var value, out var formatError))
            return LiveActionResult.Fail(formatError!);
        if (!HttpDeviceRequest.TryParse(definition.Set, out var template, out var parseError))
            return LiveActionResult.Fail($"'{point}': set {parseError}");

        var result = await RequestAsync(template.Fill(inserted), [], cancellationToken);
        if (!result.Ok)
            return LiveActionResult.Fail(result.Message);

        // 응답에 값이 없는 장치는 보낸 값을 믿는다. 물어볼 수 있으면 물어서 확인한다.
        if (string.IsNullOrEmpty(definition.Read))
            Hub.Publish(definition.Id, value with { Time = DateTimeOffset.Now });
        else if (!string.IsNullOrEmpty(definition.Query) && HttpDeviceRequest.TryParse(definition.Query, out var query, out _))
            await RequestAsync(query, PointsAskedBy(definition.Query), cancellationToken);
        return LiveActionResult.Ok($"{point}: {result.Message}");
    }

    private void StartPolling()
    {
        StopPolling();
        _poll = new CancellationTokenSource();
        _ = PollLoopAsync(_poll.Token);
    }

    private void StopPolling()
    {
        _poll?.Cancel();
        _poll?.Dispose();
        _poll = null;
    }

    private async Task PollLoopAsync(CancellationToken cancellationToken)
    {
        try
        {
            while (!cancellationToken.IsCancellationRequested)
            {
                await QueryAllAsync(cancellationToken);
                var seconds = Math.Clamp(_option.PollSeconds, 0, HttpDeviceDataSourceOption.MaximumPollSeconds);
                if (seconds == 0)
                    return;
                await Task.Delay(TimeSpan.FromSeconds(seconds), cancellationToken);
            }
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception exception)
        {
            Debug.WriteLine($"[HttpDevice] poll stopped: {exception}");
        }
    }

    private async Task<LiveActionResult> QueryAllAsync(CancellationToken cancellationToken)
    {
        var queries = _devicePoints.Queries.ToList();
        if (queries.Count == 0)
            return LiveActionResult.Ok("no device point has a query");

        var failures = new List<string>();
        foreach (var query in queries)
        {
            if (!HttpDeviceRequest.TryParse(query, out var request, out var error))
            {
                failures.Add(error!);
                continue;
            }
            var result = await RequestAsync(request, PointsAskedBy(query), cancellationToken);
            if (!result.Ok)
                failures.Add(result.Message);
        }
        return failures.Count == 0
            ? LiveActionResult.Ok($"sent {queries.Count} queries")
            : LiveActionResult.Fail(string.Join("; ", failures.Distinct()));
    }

    private List<DevicePointDefinition> PointsAskedBy(string query)
        => _devicePoints.Definitions.Where(d => d.Query == query).ToList();

    private sealed record RequestResult(bool Ok, string Message);

    /// <summary>
    /// 요청 하나를 보내고 online/status/response 와 맞는 장치 포인트를 내놓는다.
    /// 실패하면 <paramref name="askedPoints"/> 를 실패 값으로 (값 타일이 오래된 값을 보여주지 않게).
    /// </summary>
    private async Task<RequestResult> RequestAsync(
        HttpDeviceRequest request, IReadOnlyList<DevicePointDefinition> askedPoints, CancellationToken cancellationToken)
    {
        await _requestLock.WaitAsync(cancellationToken);
        try
        {
            var option = _option;
            var devicePoints = _devicePoints;
            var time = DateTimeOffset.Now;
            if (!request.TryResolve(option.BaseUrl, out var uri, out var resolveError))
                return Report(false, null, resolveError!, null);

            var timeoutSeconds = Math.Clamp(option.TimeoutSeconds,
                HttpDeviceDataSourceOption.MinimumTimeoutSeconds, HttpDeviceDataSourceOption.MaximumTimeoutSeconds);
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(TimeSpan.FromSeconds(timeoutSeconds));
            try
            {
                using var message = BuildMessage(request, uri, option.Headers);
                using var response = await Http.SendAsync(message, timeout.Token);
                var body = await response.Content.ReadAsStringAsync(timeout.Token);
                var status = $"HTTP {(int)response.StatusCode} {response.ReasonPhrase}".TrimEnd();
                if (!response.IsSuccessStatusCode)
                    return Report(true, status, $"{request.Method} {uri}: {status}", body);

                var updates = devicePoints.Match(body, time);
                Report(true, status, null, body);
                if (updates.Count > 0)
                    Hub.Publish(updates);
                return new RequestResult(true, $"{request.Method} {uri.PathAndQuery}: {status}");
            }
            catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
            {
                return Report(false, null, $"{uri.Host}: no answer in {timeoutSeconds}s", null);
            }
            catch (HttpRequestException exception)
            {
                return Report(false, null, $"{uri.Host}: {exception.Message}", null);
            }

            RequestResult Report(bool online, string? status, string? error, string? body)
            {
                var updates = new List<LivePointUpdate>
                {
                    new(HttpDevicePoints.Online, LiveValue.FromBoolean(online, time)),
                    new(HttpDevicePoints.Status, LiveValue.FromText(error ?? status ?? "", time)),
                };
                if (body != null)
                    updates.Add(new(HttpDevicePoints.Response, LiveValue.FromText(Shorten(body), time)));
                if (error != null)
                    updates.AddRange(askedPoints.Select(p => new LivePointUpdate(p.Id, LiveValue.Failed(error, time))));
                Hub.Publish(updates);
                return new RequestResult(error == null, error ?? status ?? "");
            }
        }
        finally
        {
            _requestLock.Release();
        }
    }

    private static HttpRequestMessage BuildMessage(HttpDeviceRequest request, Uri uri, IReadOnlyDictionary<string, string>? headers)
    {
        var message = new HttpRequestMessage(new HttpMethod(request.Method), uri);
        string? contentType = null;
        foreach (var (name, value) in headers ?? new Dictionary<string, string>())
        {
            if (string.Equals(name, "Content-Type", StringComparison.OrdinalIgnoreCase))
                contentType = value;
            else
                message.Headers.TryAddWithoutValidation(name, value);
        }
        if (request.Body != null)
        {
            message.Content = new StringContent(request.Body, Encoding.UTF8);
            message.Content.Headers.ContentType = MediaTypeHeaderValue.TryParse(
                contentType ?? (request.IsJsonBody ? "application/json" : "text/plain; charset=utf-8"), out var parsed)
                ? parsed
                : new MediaTypeHeaderValue("text/plain");
        }
        return message;
    }

    private static string Shorten(string body)
    {
        var trimmed = body.Trim();
        return trimmed.Length <= MaximumResponseLength ? trimmed : trimmed[..MaximumResponseLength] + "…";
    }
}
