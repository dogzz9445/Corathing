using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

using Corathing.Contracts.Live;

namespace Corathing.Widgets.Basics.DataSources.Variables;

// Windows/WPF 에 의존하지 않는다 (테스트 프로젝트가 이 파일을 링크해서 검증).

/// <summary>
/// 사용자 변수 하나. 데이터소스 옵션에 저장되고, 같은 id 의 포인트가 된다.
/// </summary>
public class VariableDefinition
{
    /// <summary>
    /// 포인트 id. 영문자로 시작, 영문자·숫자·<c>_ - .</c> (예: "lights", "room.temp").
    /// </summary>
    public string Id { get; set; } = "";

    /// <summary>
    /// 보여줄 이름. 비우면 id.
    /// </summary>
    public string? Name { get; set; }

    public LiveValueKind Kind { get; set; } = LiveValueKind.Boolean;

    /// <summary>
    /// 지금 값 (true, 21.5, "text"). 비우면 종류의 기본값(false, 0, "").
    /// </summary>
    public JsonNode? Value { get; set; }

    public string? Unit { get; set; }

    /// <summary>
    /// 숫자 변수의 허용 범위. 범위 밖 값으로 set 하면 거절한다.
    /// </summary>
    public double? Minimum { get; set; }

    public double? Maximum { get; set; }
}

public static partial class VariableValues
{
    /// <summary>
    /// 쓸 수 있는 정의만 고른다. id 가 비었거나 형식이 틀렸거나 겹치면 빼고 이유를 <paramref name="problems"/> 에 남긴다.
    /// </summary>
    public static List<VariableDefinition> Valid(IEnumerable<VariableDefinition>? definitions, List<string> problems)
    {
        var result = new List<VariableDefinition>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var definition in definitions ?? [])
        {
            if (definition == null)
                continue;
            if (!IdPattern().IsMatch(definition.Id ?? ""))
            {
                problems.Add($"variable id '{definition.Id}' is invalid (start with a letter; letters, digits, _ - . only)");
                continue;
            }
            if (!seen.Add(definition.Id!))
            {
                problems.Add($"variable id '{definition.Id}' is used twice");
                continue;
            }
            result.Add(definition);
        }
        return result;
    }

    public static LivePointInfo ToPoint(VariableDefinition definition) => new(
        definition.Id,
        string.IsNullOrWhiteSpace(definition.Name) ? definition.Id : definition.Name,
        definition.Kind,
        definition.Unit,
        definition.Minimum,
        definition.Maximum,
        Writable: true);

    /// <summary>
    /// 저장된 값을 포인트 값으로. 종류와 맞지 않으면 실패 값.
    /// </summary>
    public static LiveValue ToLiveValue(VariableDefinition definition, DateTimeOffset time)
    {
        var node = definition.Value;
        if (node == null)
        {
            return definition.Kind switch
            {
                LiveValueKind.Boolean => LiveValue.FromBoolean(false, time),
                LiveValueKind.Number => LiveValue.FromNumber(0, time),
                _ => LiveValue.FromText("", time),
            };
        }

        // 저장된 값이 글자로 들어온 경우("true", "21.5")도 같은 규칙으로 해석한다.
        var text = node is JsonValue value && value.TryGetValue<string>(out var s) ? s : node.ToJsonString();
        return TryParse(definition, text, out var parsed, out var error)
            ? ToLiveValueUnchecked(definition.Kind, parsed!, time)
            : LiveValue.Failed(error!, time);
    }

    /// <summary>
    /// 글자를 변수 종류에 맞게 해석한다. 참거짓은 true/false/on/off/1/0, 숫자는 소수점 '.'.
    /// </summary>
    public static bool TryParse(VariableDefinition definition, string? text, out JsonNode? value, out string? error)
    {
        value = null;
        error = null;
        var trimmed = text?.Trim() ?? "";
        switch (definition.Kind)
        {
            case LiveValueKind.Boolean:
                switch (trimmed.ToLowerInvariant())
                {
                    case "true" or "on" or "1" or "yes":
                        value = JsonValue.Create(true);
                        return true;
                    case "false" or "off" or "0" or "no":
                        value = JsonValue.Create(false);
                        return true;
                }
                error = $"'{trimmed}' is not true/false";
                return false;

            case LiveValueKind.Number:
                if (!double.TryParse(trimmed, NumberStyles.Float, CultureInfo.InvariantCulture, out var number)
                    || double.IsNaN(number) || double.IsInfinity(number))
                {
                    error = $"'{trimmed}' is not a number";
                    return false;
                }
                if (definition.Minimum is { } minimum && number < minimum
                    || definition.Maximum is { } maximum && number > maximum)
                {
                    error = $"{number.ToString(CultureInfo.InvariantCulture)} is outside "
                        + $"{definition.Minimum?.ToString(CultureInfo.InvariantCulture) ?? "-∞"}..{definition.Maximum?.ToString(CultureInfo.InvariantCulture) ?? "∞"}";
                    return false;
                }
                value = JsonValue.Create(number);
                return true;

            default:
                // 글자 변수는 받은 그대로 (따옴표로 감싼 JSON 문자열이면 벗긴다).
                var raw = text ?? "";
                if (raw.Length >= 2 && raw[0] == '"' && raw[^1] == '"')
                {
                    try
                    {
                        raw = JsonSerializer.Deserialize<string>(raw) ?? "";
                    }
                    catch (JsonException)
                    {
                    }
                }
                value = JsonValue.Create(raw);
                return true;
        }
    }

    private static LiveValue ToLiveValueUnchecked(LiveValueKind kind, JsonNode node, DateTimeOffset time) => kind switch
    {
        LiveValueKind.Boolean => LiveValue.FromBoolean(node.GetValue<bool>(), time),
        LiveValueKind.Number => LiveValue.FromNumber(node.GetValue<double>(), time),
        _ => LiveValue.FromText(node.GetValue<string>(), time),
    };

    [GeneratedRegex(@"^[A-Za-z][A-Za-z0-9_.\-]*$")]
    private static partial Regex IdPattern();
}
