using System.Text.RegularExpressions;

using Corathing.Contracts.Live;

namespace Corathing.Widgets.Basics.DataSources.Links;

// Windows/WPF 에 의존하지 않는다 (테스트 프로젝트가 이 파일을 링크해서 검증).

/// <summary>
/// 장치가 글자 명령으로 주고받는 값 하나를 포인트로 정의한다. 예: 전원
/// (<c>set: "PWR {value}"</c>, <c>query: "PWR?"</c>, <c>read: "^PWR=(\d)$"</c>).
/// </summary>
public class DevicePointDefinition
{
    /// <summary>
    /// 포인트 id. 영문자로 시작, 영문자·숫자·<c>_ - .</c>. 연결 포인트(connected 등)와 겹치면 안 된다.
    /// </summary>
    public string Id { get; set; } = "";

    public string? Name { get; set; }

    public LiveValueKind Kind { get; set; } = LiveValueKind.Boolean;

    public string? Unit { get; set; }

    public double? Minimum { get; set; }

    public double? Maximum { get; set; }

    /// <summary>
    /// set 할 때 보낼 글자. <c>{value}</c> 자리에 값이 들어간다 (참거짓은 <see cref="OnText"/>/<see cref="OffText"/>).
    /// 비우면 읽기 전용 포인트.
    /// </summary>
    public string? Set { get; set; }

    /// <summary>
    /// 값을 물어볼 때 보낼 글자. 연결 직후, 주기마다(<c>pollSeconds</c>), set 직후, refresh 때 보낸다. 비우면 묻지 않는다.
    /// </summary>
    public string? Query { get; set; }

    /// <summary>
    /// 받은 메시지에서 값을 찾는 정규식. <c>value</c> 이름 그룹, 없으면 첫 그룹, 없으면 일치한 전체가 값.
    /// 비우면 set 한 값을 그대로 믿는다 (장치가 답하지 않는 경우).
    /// </summary>
    public string? Read { get; set; }

    /// <summary>
    /// 참거짓 값을 장치 글자로 쓸 때와 읽을 때. 읽을 때는 이 글자가 아니면 true/on/1 같은 일반 규칙으로.
    /// </summary>
    public string OnText { get; set; } = "1";

    public string OffText { get; set; } = "0";
}

/// <summary>
/// 정의 목록을 검사해 두고, 받은 메시지에서 값을 뽑고, set 할 글자를 만든다.
/// </summary>
public sealed partial class DevicePointMap
{
    private static readonly TimeSpan RegexTimeout = TimeSpan.FromMilliseconds(100);

    private readonly List<(DevicePointDefinition Definition, Regex? Read)> _entries = new();

    public DevicePointMap(IEnumerable<DevicePointDefinition>? definitions, IReadOnlyCollection<string> reservedIds)
    {
        var seen = new HashSet<string>(reservedIds, StringComparer.Ordinal);
        foreach (var definition in definitions ?? [])
        {
            if (definition == null)
                continue;
            var id = definition.Id ?? "";
            if (!IdPattern().IsMatch(id))
            {
                Problems.Add($"point id '{id}' is invalid (start with a letter; letters, digits, _ - . only)");
                continue;
            }
            if (!seen.Add(id))
            {
                Problems.Add(reservedIds.Contains(id) ? $"point id '{id}' is reserved" : $"point id '{id}' is used twice");
                continue;
            }

            Regex? read = null;
            if (!string.IsNullOrEmpty(definition.Read))
            {
                try
                {
                    read = new Regex(definition.Read, RegexOptions.CultureInvariant, RegexTimeout);
                }
                catch (ArgumentException ex)
                {
                    Problems.Add($"point '{id}': read pattern is invalid ({ex.Message})");
                    continue;
                }
            }
            _entries.Add((definition, read));
        }
    }

    public List<string> Problems { get; } = new();

    public IEnumerable<DevicePointDefinition> Definitions => _entries.Select(e => e.Definition);

    public IEnumerable<string> Queries => _entries
        .Select(e => e.Definition.Query)
        .Where(q => !string.IsNullOrEmpty(q))
        .Distinct(StringComparer.Ordinal)!;

    public DevicePointDefinition? Find(string id) => _entries.FirstOrDefault(e => e.Definition.Id == id).Definition;

    public IEnumerable<LivePointInfo> ToPoints() => _entries.Select(e => new LivePointInfo(
        e.Definition.Id,
        string.IsNullOrWhiteSpace(e.Definition.Name) ? e.Definition.Id : e.Definition.Name,
        e.Definition.Kind,
        e.Definition.Unit,
        e.Definition.Minimum,
        e.Definition.Maximum,
        Description: DescribePoint(e.Definition),
        Writable: !string.IsNullOrEmpty(e.Definition.Set)));

    /// <summary>
    /// 받은 메시지 하나에 맞는 포인트 값들. 맞았지만 종류에 맞게 읽지 못하면 실패 값.
    /// </summary>
    public List<LivePointUpdate> Match(string message, DateTimeOffset time)
    {
        var updates = new List<LivePointUpdate>();
        foreach (var (definition, read) in _entries)
        {
            if (read == null)
                continue;
            Match match;
            try
            {
                match = read.Match(message);
            }
            catch (RegexMatchTimeoutException)
            {
                updates.Add(new(definition.Id, LiveValue.Failed("read pattern timed out", time)));
                continue;
            }
            if (!match.Success)
                continue;

            var group = match.Groups["value"];
            var text = group.Success ? group.Value : match.Groups.Count > 1 ? match.Groups[1].Value : match.Value;
            updates.Add(new(definition.Id, Parse(definition, text, time)));
        }
        return updates;
    }

    /// <summary>
    /// set 할 값을 해석해서 보낼 글자와 (장치가 답하지 않을 때 내놓을) 값을 만든다.
    /// </summary>
    public static bool TryFormatSet(DevicePointDefinition definition, string? valueText,
        out string message, out LiveValue value, out string? error)
    {
        message = "";
        if (string.IsNullOrEmpty(definition.Set))
        {
            value = LiveValue.Failed("not set");
            error = $"'{definition.Id}' is read-only (no set template)";
            return false;
        }
        if (!TryFormatValue(definition, valueText, out var inserted, out value, out error))
            return false;
        message = definition.Set.Replace("{value}", inserted, StringComparison.Ordinal);
        return true;
    }

    /// <summary>
    /// set 할 값을 해석해서 <c>{value}</c> 자리에 들어갈 글자와 그 값을 만든다 (참거짓은 on/off 글자, 숫자는 범위 검사).
    /// </summary>
    public static bool TryFormatValue(DevicePointDefinition definition, string? valueText,
        out string inserted, out LiveValue value, out string? error)
    {
        inserted = "";
        value = LiveValue.Failed("not set");
        error = null;
        switch (definition.Kind)
        {
            case LiveValueKind.Boolean:
                if (!TryParseDeviceBoolean(definition, valueText, out var on))
                {
                    error = $"'{valueText}' is not true/false";
                    return false;
                }
                inserted = on ? definition.OnText : definition.OffText;
                value = LiveValue.FromBoolean(on);
                return true;

            case LiveValueKind.Number:
                if (!LinkValues.TryParseNumber(valueText, out var number))
                {
                    error = $"'{valueText}' is not a number";
                    return false;
                }
                if (definition.Minimum is { } minimum && number < minimum || definition.Maximum is { } maximum && number > maximum)
                {
                    error = $"{LinkValues.FormatNumber(number)} is outside "
                        + $"{(definition.Minimum is { } lo ? LinkValues.FormatNumber(lo) : "-∞")}..{(definition.Maximum is { } hi ? LinkValues.FormatNumber(hi) : "∞")}";
                    return false;
                }
                inserted = LinkValues.FormatNumber(number);
                value = LiveValue.FromNumber(number);
                return true;

            default:
                inserted = valueText ?? "";
                value = LiveValue.FromText(inserted);
                return true;
        }
    }

    private static LiveValue Parse(DevicePointDefinition definition, string text, DateTimeOffset time)
    {
        switch (definition.Kind)
        {
            case LiveValueKind.Boolean:
                return TryParseDeviceBoolean(definition, text, out var on)
                    ? LiveValue.FromBoolean(on, time)
                    : LiveValue.Failed($"'{text}' is not {definition.OnText}/{definition.OffText}", time);
            case LiveValueKind.Number:
                return LinkValues.TryParseNumber(text, out var number)
                    ? LiveValue.FromNumber(number, time)
                    : LiveValue.Failed($"'{text}' is not a number", time);
            default:
                return LiveValue.FromText(text, time);
        }
    }

    private static bool TryParseDeviceBoolean(DevicePointDefinition definition, string? text, out bool value)
    {
        var trimmed = text?.Trim() ?? "";
        if (string.Equals(trimmed, definition.OnText, StringComparison.OrdinalIgnoreCase))
        {
            value = true;
            return true;
        }
        if (string.Equals(trimmed, definition.OffText, StringComparison.OrdinalIgnoreCase))
        {
            value = false;
            return true;
        }
        return LinkValues.TryParseBoolean(trimmed, out value);
    }

    private static string? DescribePoint(DevicePointDefinition definition)
    {
        var parts = new List<string>();
        if (!string.IsNullOrEmpty(definition.Set))
            parts.Add($"set: {definition.Set}");
        if (!string.IsNullOrEmpty(definition.Query))
            parts.Add($"query: {definition.Query}");
        if (!string.IsNullOrEmpty(definition.Read))
            parts.Add($"read: {definition.Read}");
        return parts.Count == 0 ? null : string.Join("; ", parts);
    }

    [GeneratedRegex(@"^[A-Za-z][A-Za-z0-9_.\-]*$")]
    private static partial Regex IdPattern();
}
