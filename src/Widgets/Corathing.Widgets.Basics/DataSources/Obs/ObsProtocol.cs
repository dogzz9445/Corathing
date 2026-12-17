using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace Corathing.Widgets.Basics.DataSources.Obs;

// Windows/WPF 에 의존하지 않는다 (테스트 프로젝트가 링크해서 검증).

/// <summary>
/// obs-websocket 5 (OBS 28 이상 내장) 프로토콜에서 쓰는 부분만.
/// 메시지는 <c>{"op": 번호, "d": {...}}</c> JSON 이다. 연결 순서: 서버 Hello(0) → 클라이언트 Identify(1) → 서버 Identified(2).
/// 그 뒤 요청(6)·응답(7)을 requestId 로 짝짓고, 서버가 이벤트(5)를 보낸다.
/// </summary>
public static partial class ObsProtocol
{
    public const string SubProtocol = "obswebsocket.json";
    public const int RpcVersion = 1;

    public const int Hello = 0;
    public const int Identify = 1;
    public const int Identified = 2;
    public const int Event = 5;
    public const int Request = 6;
    public const int RequestResponse = 7;

    /// <summary>
    /// 받을 이벤트: General(1) | Scenes(4) | Inputs(8) | Outputs(64).
    /// </summary>
    public const int EventSubscriptions = 1 | 4 | 8 | 64;

    /// <summary>
    /// 비밀번호가 틀렸을 때 서버가 닫는 코드.
    /// </summary>
    public const int AuthenticationFailedCloseCode = 4009;

    /// <summary>
    /// 인증 문자열: base64(sha256(base64(sha256(password + salt)) + challenge)).
    /// </summary>
    public static string Authenticate(string password, string salt, string challenge)
    {
        var secret = Convert.ToBase64String(SHA256.HashData(Encoding.UTF8.GetBytes(password + salt)));
        return Convert.ToBase64String(SHA256.HashData(Encoding.UTF8.GetBytes(secret + challenge)));
    }

    /// <summary>
    /// Hello 를 받고 보낼 Identify. 서버가 인증을 요구하는데 비밀번호가 없으면 null 과 이유.
    /// </summary>
    public static JsonObject? BuildIdentify(JsonObject helloData, string? password, out string? error)
    {
        error = null;
        var identify = new JsonObject
        {
            ["rpcVersion"] = RpcVersion,
            ["eventSubscriptions"] = EventSubscriptions,
        };
        if (helloData["authentication"] is JsonObject authentication)
        {
            if (string.IsNullOrEmpty(password))
            {
                error = "OBS asks for a password (Tools > WebSocket Server Settings)";
                return null;
            }
            identify["authentication"] = Authenticate(
                password,
                authentication["salt"]?.GetValue<string>() ?? "",
                authentication["challenge"]?.GetValue<string>() ?? "");
        }
        return Message(Identify, identify);
    }

    public static JsonObject BuildRequest(string requestType, string requestId, JsonObject? data = null)
    {
        var request = new JsonObject
        {
            ["requestType"] = requestType,
            ["requestId"] = requestId,
        };
        if (data != null)
            request["requestData"] = data;
        return Message(Request, request);
    }

    public static JsonObject Message(int op, JsonObject data) => new() { ["op"] = op, ["d"] = data };

    /// <summary>
    /// 받은 글자를 (op, d) 로. 형식이 다르면 false.
    /// </summary>
    public static bool TryParse(string text, out int op, out JsonObject data)
    {
        op = -1;
        data = new JsonObject();
        try
        {
            if (JsonNode.Parse(text) is not JsonObject message
                || message["op"] is not JsonValue opValue || !opValue.TryGetValue(out op)
                || message["d"] is not JsonObject d)
                return false;
            message.Remove("d");
            data = d;
            return true;
        }
        catch (System.Text.Json.JsonException)
        {
            return false;
        }
    }

    /// <summary>
    /// 응답(7)의 성공 여부와 실패 이유.
    /// </summary>
    public static bool IsSuccess(JsonObject responseData, out string? error)
    {
        error = null;
        var status = responseData["requestStatus"] as JsonObject;
        if (status?["result"] is JsonValue result && result.TryGetValue(out bool ok) && ok)
            return true;
        var code = status?["code"]?.ToJsonString();
        var comment = status?["comment"]?.GetValue<string>();
        error = $"{responseData["requestType"]?.GetValue<string>() ?? "request"} failed"
            + (code != null ? $" ({code})" : "") + (comment != null ? $": {comment}" : "");
        return false;
    }

    /// <summary>
    /// "01:02:03.456" → "01:02:03". 형식이 다르면 그대로.
    /// </summary>
    public static string FormatTimecode(string? timecode)
    {
        if (string.IsNullOrEmpty(timecode))
            return "";
        var dot = timecode.IndexOf('.');
        return dot > 0 ? timecode[..dot] : timecode;
    }

    public static string? GetString(JsonNode? node, string name)
        => node?[name] is JsonValue value && value.TryGetValue(out string? text) ? text : null;

    public static bool? GetBoolean(JsonNode? node, string name)
        => node?[name] is JsonValue value && value.TryGetValue(out bool flag) ? flag : null;

    /// <summary>
    /// 포인트 id 형식 (장치 포인트와 같은 규칙).
    /// </summary>
    public static bool IsValidPointId(string? id) => id != null && PointIdPattern().IsMatch(id);

    /// <summary>
    /// 설정 화면의 "id = 입력 이름" 줄들을 목록으로.
    /// </summary>
    public static List<ObsAudioInput> ParseInputLines(string? text, List<string>? problems = null)
    {
        var inputs = new List<ObsAudioInput>();
        foreach (var raw in (text ?? "").Split('\n'))
        {
            var line = raw.Trim();
            if (line.Length == 0 || line.StartsWith('#'))
                continue;
            var equals = line.IndexOf('=');
            if (equals <= 0)
            {
                problems?.Add($"'{line}' needs 'id = input name'");
                continue;
            }
            inputs.Add(new ObsAudioInput { Id = line[..equals].Trim(), Input = line[(equals + 1)..].Trim() });
        }
        return inputs;
    }

    public static string FormatInputLines(IEnumerable<ObsAudioInput>? inputs)
        => string.Join(Environment.NewLine, (inputs ?? []).Select(i => $"{i.Id} = {i.Input}"));

    [GeneratedRegex(@"^[A-Za-z][A-Za-z0-9_.\-]*$")]
    private static partial Regex PointIdPattern();
}
