using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using System.Text;

using Corathing.Contracts.Bases;
using Corathing.Contracts.Live;
using Corathing.Widgets.Basics.DataSources.HttpDevices;
using Corathing.Widgets.Basics.DataSources.Links;

namespace Corathing.Contracts.Utils.Tests;

public class HttpDeviceRequestTests
{
    [Theory]
    [InlineData("/cm?cmnd=Power", "GET", "/cm?cmnd=Power", null)]
    [InlineData("  post /api/x {\"a\": 1}  ", "POST", "/api/x", "{\"a\": 1}")]
    [InlineData("PUT http://h/x hello world", "PUT", "http://h/x", "hello world")]
    public void Parses_method_target_and_body(string line, string method, string target, string? body)
    {
        Assert.True(HttpDeviceRequest.TryParse(line, out var request, out var error), error);
        Assert.Equal(new HttpDeviceRequest(method, target, body), request);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("POST")]
    public void Rejects_empty_or_method_only(string line)
    {
        Assert.False(HttpDeviceRequest.TryParse(line, out _, out var error));
        Assert.NotNull(error);
    }

    [Fact]
    public void Fill_escapes_for_url_and_json()
    {
        HttpDeviceRequest.TryParse("/cm?cmnd=Dimmer%20{value}", out var path, out _);
        Assert.Equal("/cm?cmnd=Dimmer%2050", path.Fill("50").Target);
        Assert.Equal("/cm?cmnd=Dimmer%20a%20b%26c", path.Fill("a b&c").Target);

        HttpDeviceRequest.TryParse("POST /api {\"name\":\"{value}\"}", out var json, out _);
        Assert.True(json.IsJsonBody);
        Assert.Equal("{\"name\":\"say \\\"hi\\\" 한글\"}", json.Fill("say \"hi\" 한글").Body);

        HttpDeviceRequest.TryParse("POST /raw level={value}", out var raw, out _);
        Assert.False(raw.IsJsonBody);
        Assert.Equal("level=a \"b\"", raw.Fill("a \"b\"").Body);
    }

    [Theory]
    [InlineData("http://192.168.0.5", "/cm?cmnd=Power", "http://192.168.0.5/cm?cmnd=Power")]
    [InlineData("192.168.0.5/", "rpc/Switch.GetStatus?id=0", "http://192.168.0.5/rpc/Switch.GetStatus?id=0")]
    [InlineData("https://ha.local:8123/", "/api/states/light.desk", "https://ha.local:8123/api/states/light.desk")]
    [InlineData(null, "http://other/x", "http://other/x")]
    [InlineData("http://base", "https://other/x", "https://other/x")]
    public void Resolves_against_base_url(string? baseUrl, string target, string expected)
    {
        Assert.True(new HttpDeviceRequest("GET", target, null).TryResolve(baseUrl, out var uri, out var error), error);
        Assert.Equal(expected, uri.ToString());
    }

    [Fact]
    public void Path_without_base_url_is_an_error()
    {
        Assert.False(new HttpDeviceRequest("GET", "/x", null).TryResolve(" ", out _, out var error));
        Assert.Contains("base URL", error);
    }

    [Fact]
    public void Header_lines_round_trip_and_report_bad_lines()
    {
        var problems = new List<string>();
        var headers = HttpDeviceRequest.ParseHeaderLines("Authorization: Bearer a:b\n# comment\n\nbroken\nX-Key : 1 ", problems);
        Assert.Equal("Bearer a:b", headers["authorization"]);
        Assert.Equal("1", headers["X-Key"]);
        Assert.Single(problems);
        Assert.Equal(headers, HttpDeviceRequest.ParseHeaderLines(HttpDeviceRequest.FormatHeaderLines(headers)));
    }
}

/// <summary>
/// 루프백 HTTP 서버를 가짜 장치(Tasmota 비슷한)로 두고 HTTP 장치 데이터소스를 검증한다.
/// </summary>
public sealed class HttpDeviceDataSourceTests : IDisposable
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(10);

    private readonly HttpListener _listener = new();
    private readonly ConcurrentQueue<string> _requests = new();
    private readonly CancellationTokenSource _stop = new();
    private volatile bool _power;
    private volatile int _failWith;

    public HttpDeviceDataSourceTests()
    {
        SynchronizationContext.SetSynchronizationContext(null);
        var probe = new TcpListener(IPAddress.Loopback, 0);
        probe.Start();
        Port = ((IPEndPoint)probe.LocalEndpoint).Port;
        probe.Stop();
        _listener.Prefixes.Add($"http://127.0.0.1:{Port}/");
        _listener.Start();
        _ = ServeAsync();
    }

    private int Port { get; }

    public void Dispose()
    {
        _stop.Cancel();
        _listener.Close();
    }

    private async Task ServeAsync()
    {
        while (!_stop.IsCancellationRequested)
        {
            HttpListenerContext context;
            try
            {
                context = await _listener.GetContextAsync();
            }
            catch (Exception) when (_stop.IsCancellationRequested)
            {
                return;
            }
            catch (HttpListenerException)
            {
                return;
            }

            using var reader = new StreamReader(context.Request.InputStream, Encoding.UTF8);
            var body = await reader.ReadToEndAsync();
            var auth = context.Request.Headers["Authorization"];
            var query = context.Request.Url!.PathAndQuery;
            _requests.Enqueue($"{context.Request.HttpMethod} {query}{(body.Length > 0 ? " " + body : "")}{(auth != null ? $" [{auth}]" : "")}");

            string reply;
            var status = 200;
            if (_failWith != 0)
            {
                status = _failWith;
                reply = "{\"error\":\"broken\"}";
            }
            else if (query == "/cm?cmnd=Power%20ON" || query == "/cm?cmnd=Power%20OFF")
            {
                _power = query.EndsWith("ON", StringComparison.Ordinal);
                reply = $"{{\"POWER\":\"{(_power ? "ON" : "OFF")}\"}}";
            }
            else if (query == "/cm?cmnd=Power")
            {
                reply = $"{{\"POWER\":\"{(_power ? "ON" : "OFF")}\"}}";
            }
            else
            {
                reply = "{}";
            }

            context.Response.StatusCode = status;
            var bytes = Encoding.UTF8.GetBytes(reply);
            context.Response.ContentType = "application/json";
            await context.Response.OutputStream.WriteAsync(bytes);
            context.Response.Close();
        }
    }

    private HttpDeviceDataSourceContext Create(int pollSeconds = 0, string? baseUrl = null)
    {
        var context = new HttpDeviceDataSourceContext();
        context.OnStateChanged(new DataSourceState
        {
            CoreSettings = new DataSourceCoreState(),
            CustomSettigns = new HttpDeviceDataSourceOption
            {
                BaseUrl = baseUrl ?? $"http://127.0.0.1:{Port}",
                Headers = new Dictionary<string, string> { ["Authorization"] = "Bearer token" },
                PollSeconds = pollSeconds,
                TimeoutSeconds = 3,
                Points =
                [
                    new DevicePointDefinition
                    {
                        Id = "power",
                        Set = "/cm?cmnd=Power%20{value}",
                        Query = "/cm?cmnd=Power",
                        Read = "\"POWER\\d?\":\"(ON|OFF)\"",
                        OnText = "ON",
                        OffText = "OFF",
                    },
                    new DevicePointDefinition
                    {
                        Id = "level",
                        Kind = LiveValueKind.Number,
                        Minimum = 0,
                        Maximum = 100,
                        Set = "POST /level {\"v\":{value}}",
                    },
                ],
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
    public async Task Polls_while_subscribed_and_toggles_through_set_request()
    {
        var context = Create(pollSeconds: 1);
        Assert.Contains(context.Points, p => p.Id == "power" && p.Writable && p.Kind == LiveValueKind.Boolean);
        Assert.Contains(context.Points, p => p.Id == "level" && p.Writable);

        using (context.Subscribe("power", _ => { }))
        {
            await Until(() => context.GetLatest("power") is { IsGood: true, Boolean: false });
            Assert.Equal(true, context.GetLatest(HttpDevicePoints.Online)!.Boolean);
            Assert.Contains("GET /cm?cmnd=Power [Bearer token]", _requests);

            var result = await context.InvokeAsync(LiveActions.Toggle, Args(("point", "power")));
            Assert.True(result.Success, result.Message);
            Assert.True(_power);
            Assert.Equal(true, context.GetLatest("power")!.Boolean);
            Assert.Contains("GET /cm?cmnd=Power%20ON [Bearer token]", _requests);
            Assert.Contains("POWER", context.GetLatest(HttpDevicePoints.Response)!.Text);

            // 장치에서 바뀐 값도 다음 물음에 따라온다.
            _power = false;
            await Until(() => context.GetLatest("power")?.Boolean == false);
        }
    }

    [Fact]
    public async Task Set_without_read_trusts_the_sent_value_and_checks_range()
    {
        var context = Create();
        var result = await context.InvokeAsync(LiveActions.Set, Args(("point", "level"), ("value", "40")));
        Assert.True(result.Success, result.Message);
        Assert.Equal(40, context.GetLatest("level")!.Number);
        Assert.Contains("POST /level {\"v\":40} [Bearer token]", _requests);

        var outside = await context.InvokeAsync(LiveActions.Set, Args(("point", "level"), ("value", "140")));
        Assert.False(outside.Success);
        Assert.Contains("outside", outside.Message);

        var unknown = await context.InvokeAsync(LiveActions.Set, Args(("point", "online"), ("value", "true")));
        Assert.False(unknown.Success);
        Assert.Contains("Settable: power, level", unknown.Message);
    }

    [Fact]
    public async Task Send_action_sends_any_request_line()
    {
        var context = Create();
        var result = await context.InvokeAsync(HttpDevicePoints.Send, Args(("value", "PUT /anything hello")));
        Assert.True(result.Success, result.Message);
        Assert.Contains("PUT /anything hello [Bearer token]", _requests);
        Assert.Equal("{}", context.GetLatest(HttpDevicePoints.Response)!.Text);
    }

    [Fact]
    public async Task Http_errors_and_unreachable_devices_are_reported()
    {
        var context = Create();
        _failWith = 500;
        var failed = await context.InvokeAsync(LiveActions.Refresh);
        Assert.False(failed.Success);
        Assert.Contains("500", failed.Message);
        Assert.Equal(true, context.GetLatest(HttpDevicePoints.Online)!.Boolean);
        Assert.False(context.GetLatest("power")!.IsGood);

        // 아무도 듣지 않는 포트.
        var probe = new TcpListener(IPAddress.Loopback, 0);
        probe.Start();
        var closedPort = ((IPEndPoint)probe.LocalEndpoint).Port;
        probe.Stop();
        var offline = Create(baseUrl: $"http://127.0.0.1:{closedPort}");
        var result = await offline.InvokeAsync(LiveActions.Refresh);
        Assert.False(result.Success);
        Assert.Equal(false, offline.GetLatest(HttpDevicePoints.Online)!.Boolean);
        Assert.False(offline.GetLatest("power")!.IsGood);
        Assert.Contains("127.0.0.1", offline.GetLatest(HttpDevicePoints.Status)!.Text);
    }

    [Fact]
    public void Bad_definitions_are_reported_and_left_out()
    {
        var context = new HttpDeviceDataSourceContext();
        context.OnStateChanged(new DataSourceState
        {
            CoreSettings = new DataSourceCoreState(),
            CustomSettigns = new HttpDeviceDataSourceOption
            {
                Points =
                [
                    new DevicePointDefinition { Id = "status", Set = "/x" },
                    new DevicePointDefinition { Id = "bad", Set = "POST" },
                ],
            },
        });
        Assert.Contains(context.Problems, p => p.Contains("reserved"));
        Assert.Contains(context.Problems, p => p.Contains("'bad'") && p.Contains("no path"));
    }
}
