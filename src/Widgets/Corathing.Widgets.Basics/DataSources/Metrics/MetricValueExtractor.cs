using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

using Corathing.Contracts.Live;

namespace Corathing.Widgets.Basics.DataSources.Metrics;

// Windows/WPF 에 의존하지 않는다 (테스트 프로젝트가 이 파일을 링크해서 검증).

/// <summary>
/// HTTP 응답이나 명령 출력에서 값 하나를 뽑는다.
/// </summary>
public static partial class MetricValueExtractor
{
    /// <summary>
    /// <paramref name="path"/> 가 비어 있으면 출력 전체(앞뒤 공백 제거)를 값으로 본다.
    /// 경로는 점과 대괄호 인덱스: <c>data.items[0].value</c>, <c>[2]</c>, 앞의 <c>$.</c> 는 있어도 된다.
    /// 문자열 값은 숫자/참거짓으로 읽히면 그렇게 바꾼다. 객체·배열은 JSON 글자로 돌려준다.
    /// </summary>
    public static LiveValue Extract(string? output, string? path, DateTimeOffset time)
    {
        output ??= "";
        if (string.IsNullOrWhiteSpace(path))
            return FromWhole(output, time);

        JsonNode? node;
        try
        {
            node = JsonNode.Parse(output);
        }
        catch (JsonException exception)
        {
            return LiveValue.Failed($"output is not JSON: {exception.Message}", time);
        }

        if (!TryParsePath(path, out var segments, out var pathError))
            return LiveValue.Failed(pathError!, time);

        foreach (var segment in segments)
        {
            node = segment switch
            {
                string name when node is JsonObject obj => obj.TryGetPropertyValue(name, out var child) ? child : Missing,
                int index when node is JsonArray array => index >= 0 && index < array.Count ? array[index] : Missing,
                _ => Missing,
            };
            if (ReferenceEquals(node, Missing))
                return LiveValue.Failed($"path '{path}' not found", time);
        }
        return FromNode(node, time);
    }

    /// <summary>
    /// 경로를 이름(string)과 인덱스(int) 목록으로 나눈다.
    /// </summary>
    public static bool TryParsePath(string path, out List<object> segments, out string? error)
    {
        segments = new List<object>();
        error = null;
        var text = path.Trim();
        if (text.StartsWith('$'))
            text = text[1..].TrimStart('.');
        if (text.Length == 0)
            return true;

        foreach (var part in text.Split('.'))
        {
            var match = SegmentPattern().Match(part);
            if (!match.Success)
            {
                error = $"invalid path segment '{part}' in '{path}' (use name, name[0] or [0])";
                return false;
            }
            if (match.Groups["name"].Success && match.Groups["name"].Value.Length > 0)
                segments.Add(match.Groups["name"].Value);
            foreach (Capture index in match.Groups["index"].Captures)
                segments.Add(int.Parse(index.Value));
        }
        return true;
    }

    private static readonly JsonNode Missing = JsonValue.Create("__missing__")!;

    private static LiveValue FromWhole(string output, DateTimeOffset time)
    {
        var trimmed = output.Trim();
        // JSON 문자열 하나("abc")면 따옴표를 벗긴다.
        if (trimmed.Length >= 2 && trimmed[0] == '"' && trimmed[^1] == '"')
        {
            try
            {
                return LiveValue.Parse(JsonSerializer.Deserialize<string>(trimmed), time);
            }
            catch (JsonException)
            {
            }
        }
        return LiveValue.Parse(trimmed, time);
    }

    private static LiveValue FromNode(JsonNode? node, DateTimeOffset time)
    {
        switch (node)
        {
            case null:
                return LiveValue.Failed("value is null", time);
            case JsonValue value when value.TryGetValue<bool>(out var boolean):
                return LiveValue.FromBoolean(boolean, time);
            case JsonValue value when value.TryGetValue<string>(out var text):
                return LiveValue.Parse(text, time);
            case JsonValue value:
                // 숫자는 원문 그대로 다시 읽는다 (정수/실수 구분 없이).
                return LiveValue.Parse(value.ToJsonString(), time);
            default:
                return LiveValue.FromText(node.ToJsonString(), time);
        }
    }

    [GeneratedRegex(@"^(?<name>[^\[\]]*)(\[(?<index>\d+)\])*$")]
    private static partial Regex SegmentPattern();
}
