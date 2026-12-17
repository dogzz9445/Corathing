using System.Text.Encodings.Web;
using System.Text.Json;

namespace Corathing.Widgets.Basics.DataSources.HttpDevices;

// Windows/WPF 에 의존하지 않는다 (테스트 프로젝트가 링크해서 검증).

/// <summary>
/// HTTP 장치에 보낼 요청 한 줄: <c>[메서드] 경로또는URL [본문]</c>.
/// 예: <c>/cm?cmnd=Power%20ON</c>, <c>POST /api/services/light/toggle {"entity_id":"light.desk"}</c>.
/// 메서드를 생략하면 GET. 경로는 공백 없이 쓰고(공백은 <c>%20</c>), 그 뒤 나머지가 본문이다.
/// </summary>
public sealed record HttpDeviceRequest(string Method, string Target, string? Body)
{
    private static readonly string[] Methods = ["GET", "POST", "PUT", "PATCH", "DELETE", "HEAD"];

    private static readonly JavaScriptEncoder Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping;

    public static bool TryParse(string? line, out HttpDeviceRequest request, out string? error)
    {
        request = new HttpDeviceRequest("GET", "", null);
        error = null;
        var rest = line?.Trim() ?? "";
        if (rest.Length == 0)
        {
            error = "empty request";
            return false;
        }

        var method = "GET";
        var first = NextToken(ref rest);
        if (Methods.Contains(first.ToUpperInvariant()))
        {
            method = first.ToUpperInvariant();
            first = NextToken(ref rest);
            if (first.Length == 0)
            {
                error = $"'{line}' has a method but no path";
                return false;
            }
        }

        request = new HttpDeviceRequest(method, first, rest.Length == 0 ? null : rest);
        return true;
    }

    /// <summary>
    /// 본문이 JSON 처럼 보이는가 ({ 또는 [ 로 시작). 그러면 Content-Type 이 application/json.
    /// </summary>
    public bool IsJsonBody => Body is { } body && (body.StartsWith('{') || body.StartsWith('['));

    /// <summary>
    /// <c>{value}</c> 자리를 채운다. 경로에서는 URL 인코딩, JSON 본문에서는 JSON 문자열 이스케이프, 그 외 본문은 그대로.
    /// </summary>
    public HttpDeviceRequest Fill(string inserted) => this with
    {
        Target = Target.Replace("{value}", Uri.EscapeDataString(inserted), StringComparison.Ordinal),
        Body = Body?.Replace("{value}",
            IsJsonBody ? JsonEncodedText.Encode(inserted, Encoder).ToString() : inserted,
            StringComparison.Ordinal),
    };

    /// <summary>
    /// 절대 URL 이면 그대로, 아니면 기본 주소 뒤에 붙인다.
    /// </summary>
    public bool TryResolve(string? baseUrl, out Uri uri, out string? error)
    {
        uri = null!;
        error = null;
        if (Uri.TryCreate(Target, UriKind.Absolute, out var absolute)
            && (absolute.Scheme == Uri.UriSchemeHttp || absolute.Scheme == Uri.UriSchemeHttps))
        {
            uri = absolute;
            return true;
        }

        var root = baseUrl?.Trim() ?? "";
        if (root.Length == 0)
        {
            error = $"'{Target}' is a path; set the base URL";
            return false;
        }
        if (!root.Contains("://", StringComparison.Ordinal))
            root = "http://" + root;
        var text = root.TrimEnd('/') + "/" + Target.TrimStart('/');
        if (!Uri.TryCreate(text, UriKind.Absolute, out var combined)
            || combined.Scheme != Uri.UriSchemeHttp && combined.Scheme != Uri.UriSchemeHttps)
        {
            error = $"'{text}' is not an http(s) URL";
            return false;
        }
        uri = combined;
        return true;
    }

    public override string ToString() => Body == null ? $"{Method} {Target}" : $"{Method} {Target} {Body}";

    /// <summary>
    /// "이름: 값" 한 줄에 하나인 글자를 헤더 사전으로. 빈 줄과 # 으로 시작하는 줄은 건너뛴다.
    /// </summary>
    public static Dictionary<string, string> ParseHeaderLines(string? text, List<string>? problems = null)
    {
        var headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var raw in (text ?? "").Split('\n'))
        {
            var line = raw.Trim();
            if (line.Length == 0 || line.StartsWith('#'))
                continue;
            var colon = line.IndexOf(':');
            if (colon <= 0)
            {
                problems?.Add($"header '{line}' needs 'Name: value'");
                continue;
            }
            headers[line[..colon].Trim()] = line[(colon + 1)..].Trim();
        }
        return headers;
    }

    public static string FormatHeaderLines(IReadOnlyDictionary<string, string>? headers)
        => headers == null ? "" : string.Join(Environment.NewLine, headers.Select(h => $"{h.Key}: {h.Value}"));

    private static string NextToken(ref string rest)
    {
        var end = 0;
        while (end < rest.Length && !char.IsWhiteSpace(rest[end]))
            end++;
        var token = rest[..end];
        rest = rest[end..].TrimStart();
        return token;
    }
}
