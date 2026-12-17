using System.Diagnostics;
using System.Net.Http;
using System.Text;

using Corathing.Contracts.Attributes;
using Corathing.Contracts.Bases;
using Corathing.Contracts.DataContexts;
using Corathing.Contracts.Live;
using Corathing.Contracts.Services;

namespace Corathing.Widgets.Basics.DataSources.Metrics;

/// <summary>
/// URL 을 주기적으로 GET 하거나 프로그램을 실행해서, 출력에서 값 하나를 뽑아 포인트로 내놓는다.
/// 구독하는 위젯이 있을 때만 갱신한다.
/// <para>
/// 포인트: <c>value</c> (뽑은 값), <c>ok</c> (요청/실행 성공), <c>latency</c> (ms), <c>status</c> (HTTP 상태 코드 또는 종료 코드).
/// 액션: <c>refresh</c> (지금 한 번 갱신).
/// </para>
/// </summary>
[EntryCoraDataSource(
    dataSourceType: typeof(MetricDataSourceContext),
    optionType: typeof(MetricDataSourceOption),
    settingsContextType: typeof(MetricDataSourceOptionContext),
    name: "Metric",
    description: "Polls a URL or runs a command and reads one value from its output.",
    defaultTitle: "Metric"
)]
[EntryCoraDataSourceDefaultTitle(ApplicationLanguage.en_US, "Metric")]
[EntryCoraDataSourceDefaultTitle(ApplicationLanguage.ko_KR, "지표")]
[EntryCoraDataSourceName(ApplicationLanguage.en_US, "Metric")]
[EntryCoraDataSourceName(ApplicationLanguage.ko_KR, "지표")]
[EntryCoraDataSourceDescription(ApplicationLanguage.en_US, "Polls a URL or runs a command and reads one value from its output.")]
[EntryCoraDataSourceDescription(ApplicationLanguage.ko_KR, "URL 을 호출하거나 명령을 실행해서 출력에서 값 하나를 읽습니다.")]
public class MetricDataSourceContext : LiveDataSourceContext
{
    public const string Value = "value";
    public const string Ok = "ok";
    public const string Latency = "latency";
    public const string Status = "status";

    private static readonly HttpClient Http = new(new SocketsHttpHandler
    {
        PooledConnectionLifetime = TimeSpan.FromMinutes(5),
    })
    {
        Timeout = Timeout.InfiniteTimeSpan,
    };

    private static readonly LiveActionInfo[] SupportedActions =
    [
        new(LiveActions.Refresh, "Refresh", "Fetch the value once now."),
    ];

    private readonly SemaphoreSlim _fetchLock = new(1, 1);
    private MetricDataSourceOption _option = new();
    private CancellationTokenSource? _loop;

    public MetricDataSourceContext()
    {
        Hub.SetPoints(BuildPoints(_option));
    }

    public override IReadOnlyList<LiveActionInfo> Actions => SupportedActions;

    public override void OnStateChanged(DataSourceState state)
    {
        _option = state.CustomSettigns as MetricDataSourceOption ?? new MetricDataSourceOption();
        Hub.SetPoints(BuildPoints(_option));
        Hub.HistoryCapacity = Math.Clamp(_option.HistoryLength, 2, 3_600);
    }

    protected override void OnStartLive()
    {
        _loop = new CancellationTokenSource();
        _ = RunLoopAsync(_loop.Token);
    }

    protected override void OnStopLive()
    {
        _loop?.Cancel();
        _loop?.Dispose();
        _loop = null;
    }

    protected override async Task<LiveActionResult> OnInvokeAsync(
        LiveActionInfo action, IReadOnlyDictionary<string, string> arguments, CancellationToken cancellationToken)
    {
        var result = await FetchAsync(cancellationToken);
        return result.Ok
            ? LiveActionResult.Ok()
            : LiveActionResult.Fail(result.Error ?? "failed");
    }

    public override void OnDestroy()
    {
        base.OnDestroy();
        OnStopLive();
    }

    private static IEnumerable<LivePointInfo> BuildPoints(MetricDataSourceOption option) =>
    [
        new(Value, "Value", Unit: option.Unit, Minimum: option.Minimum, Maximum: option.Maximum),
        new(Ok, "OK", LiveValueKind.Boolean, Description: "Request or command succeeded."),
        new(Latency, "Latency", Unit: "ms", Minimum: 0),
        new(Status, "Status", Description: "HTTP status code or process exit code."),
    ];

    private async Task RunLoopAsync(CancellationToken cancellationToken)
    {
        try
        {
            while (!cancellationToken.IsCancellationRequested)
            {
                await FetchAsync(cancellationToken);
                var interval = Math.Clamp(_option.IntervalSeconds,
                    MetricDataSourceOption.MinimumIntervalSeconds, MetricDataSourceOption.MaximumIntervalSeconds);
                await Task.Delay(TimeSpan.FromSeconds(interval), cancellationToken);
            }
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception exception)
        {
            Debug.WriteLine($"[Metric] loop stopped: {exception}");
        }
    }

    private sealed record FetchResult(bool Ok, int? Status, string? Output, string? Error);

    private async Task<FetchResult> FetchAsync(CancellationToken cancellationToken)
    {
        await _fetchLock.WaitAsync(cancellationToken);
        try
        {
            var option = _option;
            var time = DateTimeOffset.Now;
            var timeoutSeconds = Math.Clamp(option.TimeoutSeconds,
                MetricDataSourceOption.MinimumTimeoutSeconds, MetricDataSourceOption.MaximumTimeoutSeconds);
            var stopwatch = Stopwatch.StartNew();

            FetchResult result;
            using (var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken))
            {
                timeout.CancelAfter(TimeSpan.FromSeconds(timeoutSeconds));
                try
                {
                    result = option.Kind == MetricSourceKind.Command
                        ? await RunCommandAsync(option, timeout.Token)
                        : await GetHttpAsync(option, timeout.Token);
                }
                catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
                {
                    result = new FetchResult(false, null, null, $"timed out after {timeoutSeconds}s");
                }
                catch (Exception exception) when (exception is HttpRequestException or InvalidOperationException
                                                  or System.ComponentModel.Win32Exception or UriFormatException)
                {
                    result = new FetchResult(false, null, null, exception.Message);
                }
            }
            stopwatch.Stop();

            var value = result.Ok
                ? MetricValueExtractor.Extract(result.Output, option.ValuePath, time)
                : LiveValue.Failed(result.Error ?? "failed", time);
            Hub.Publish(
            [
                new LivePointUpdate(Value, value),
                new LivePointUpdate(Ok, LiveValue.FromBoolean(result.Ok, time)),
                new LivePointUpdate(Latency, LiveValue.FromNumber(stopwatch.Elapsed.TotalMilliseconds, time)),
                new LivePointUpdate(Status, result.Status is { } status
                    ? LiveValue.FromNumber(status, time)
                    : LiveValue.Failed(result.Error ?? "no status", time)),
            ]);

            // 출력은 받았지만 값을 못 뽑았으면 실패로 알린다 (refresh 액션 결과).
            return result.Ok && !value.IsGood ? result with { Ok = false, Error = value.Error } : result;
        }
        finally
        {
            _fetchLock.Release();
        }
    }

    private static async Task<FetchResult> GetHttpAsync(MetricDataSourceOption option, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(option.Url))
            return new FetchResult(false, null, null, "no URL set");

        using var response = await Http.GetAsync(option.Url.Trim(), cancellationToken);
        var body = await response.Content.ReadAsStringAsync(cancellationToken);
        var status = (int)response.StatusCode;
        return response.IsSuccessStatusCode
            ? new FetchResult(true, status, body, null)
            : new FetchResult(false, status, body, $"HTTP {status} {response.ReasonPhrase}");
    }

    private static async Task<FetchResult> RunCommandAsync(MetricDataSourceOption option, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(option.Command))
            return new FetchResult(false, null, null, "no command set");

        var startInfo = new ProcessStartInfo
        {
            FileName = option.Command.Trim(),
            Arguments = option.Arguments ?? "",
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
        };

        using var process = Process.Start(startInfo)
            ?? throw new InvalidOperationException($"could not start '{option.Command}'");
        try
        {
            var output = process.StandardOutput.ReadToEndAsync(cancellationToken);
            var error = process.StandardError.ReadToEndAsync(cancellationToken);
            await process.WaitForExitAsync(cancellationToken);
            var stdout = await output;
            var stderr = await error;

            if (process.ExitCode == 0)
                return new FetchResult(true, 0, stdout, null);
            var firstLine = stderr.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).FirstOrDefault();
            return new FetchResult(false, process.ExitCode, stdout, firstLine ?? $"exit code {process.ExitCode}");
        }
        catch (OperationCanceledException)
        {
            try
            {
                if (!process.HasExited)
                    process.Kill(entireProcessTree: true);
            }
            catch (InvalidOperationException)
            {
            }
            throw;
        }
    }
}
