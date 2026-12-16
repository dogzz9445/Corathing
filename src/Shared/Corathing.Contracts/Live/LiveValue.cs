using System.Globalization;

namespace Corathing.Contracts.Live;

public enum LiveValueKind
{
    Number,
    Text,
    Boolean,
}

/// <summary>
/// 한 시점의 값. 숫자/글자/참거짓 중 하나를 담고, 읽기에 실패했으면 <see cref="Error"/> 가 있다.
/// </summary>
public sealed record LiveValue(
    DateTimeOffset Time,
    double? Number = null,
    string? Text = null,
    bool? Boolean = null,
    string? Error = null)
{
    public bool IsGood => Error == null;

    public LiveValueKind Kind =>
        Number != null ? LiveValueKind.Number :
        Boolean != null ? LiveValueKind.Boolean :
        LiveValueKind.Text;

    public static LiveValue FromNumber(double value, DateTimeOffset? time = null)
        => new(time ?? DateTimeOffset.Now, Number: value);

    public static LiveValue FromText(string? value, DateTimeOffset? time = null)
        => new(time ?? DateTimeOffset.Now, Text: value ?? "");

    public static LiveValue FromBoolean(bool value, DateTimeOffset? time = null)
        => new(time ?? DateTimeOffset.Now, Boolean: value);

    public static LiveValue Failed(string error, DateTimeOffset? time = null)
        => new(time ?? DateTimeOffset.Now, Error: error);

    /// <summary>
    /// 그래프용 숫자. 숫자가 아니면 참=1, 거짓=0, 그 외 NaN.
    /// </summary>
    public double AsDouble() =>
        Number ?? (Boolean == null ? double.NaN : Boolean.Value ? 1 : 0);

    /// <summary>
    /// 글자를 숫자/참거짓으로 해석한다. "42", "3.5" → 숫자, "true"/"false" → 참거짓, 나머지는 글자.
    /// </summary>
    public static LiveValue Parse(string? text, DateTimeOffset? time = null)
    {
        var trimmed = text?.Trim() ?? "";
        if (double.TryParse(trimmed, NumberStyles.Float, CultureInfo.InvariantCulture, out var number)
            && !double.IsNaN(number) && !double.IsInfinity(number))
            return FromNumber(number, time);
        if (bool.TryParse(trimmed, out var boolean))
            return FromBoolean(boolean, time);
        return FromText(trimmed, time);
    }
}

/// <summary>
/// 데이터소스가 내놓는 값 하나의 설명. 위젯 설정과 카탈로그에서 고를 때 쓴다.
/// </summary>
/// <param name="Id">데이터소스 안에서 고유한 id. 매니페스트의 위젯 옵션에 그대로 적는다 (예: "cpu", "value").</param>
/// <param name="Unit">"%", "B", "B/s", "ms" 는 표시할 때 단위에 맞게 줄여 쓴다. 그 외는 값 뒤에 그대로 붙인다.</param>
public sealed record LivePointInfo(
    string Id,
    string Name,
    LiveValueKind Kind = LiveValueKind.Number,
    string? Unit = null,
    double? Minimum = null,
    double? Maximum = null,
    string? Description = null);

public sealed record LivePointUpdate(string PointId, LiveValue Value);

public sealed record LiveActionParameter(string Name, string? Description = null, bool Required = false);

/// <summary>
/// 데이터소스에 시킬 수 있는 일. 값은 읽기 전용이고, 바꾸는 일은 모두 액션으로 한다 (예: "refresh", "set", "send").
/// </summary>
public sealed record LiveActionInfo(
    string Id,
    string Name,
    string? Description = null,
    IReadOnlyList<LiveActionParameter>? Parameters = null);

public sealed record LiveActionResult(bool Success, string? Message = null)
{
    public static LiveActionResult Ok(string? message = null) => new(true, message);

    public static LiveActionResult Fail(string message) => new(false, message);
}
