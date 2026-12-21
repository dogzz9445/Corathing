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
/// <param name="Writable">이 포인트를 <see cref="LiveActions.Set"/> 액션으로 바꿀 수 있다. 쓰기 경로는 따로 없고 액션뿐이다.</param>
public sealed record LivePointInfo(
    string Id,
    string Name,
    LiveValueKind Kind = LiveValueKind.Number,
    string? Unit = null,
    double? Minimum = null,
    double? Maximum = null,
    string? Description = null,
    bool Writable = false);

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

/// <summary>
/// 여러 데이터소스가 같은 뜻으로 쓰는 액션 id 와 인자 이름. 이 관례를 따르면 토글·입력 같은 범용 위젯이 그대로 붙는다.
/// </summary>
public static class LiveActions
{
    /// <summary>지금 값을 다시 읽는다. 인자 없음.</summary>
    public const string Refresh = "refresh";

    /// <summary>쓸 수 있는 포인트(<see cref="LivePointInfo.Writable"/>)의 값을 바꾼다. 인자: <see cref="PointArgument"/>, <see cref="ValueArgument"/>.</summary>
    public const string Set = "set";

    /// <summary>참거짓 포인트를 뒤집는다. 인자: <see cref="PointArgument"/>.</summary>
    public const string Toggle = "toggle";

    public const string PointArgument = "point";

    /// <summary>값은 글자로 넘긴다 ("true", "42", "abc"). 데이터소스가 포인트 종류에 맞게 해석한다.</summary>
    public const string ValueArgument = "value";

    // 항목 목록(ILiveItemSource) 액션. 필드 값은 필드 id 를 인자 이름으로 그대로 넘긴다.

    /// <summary>항목을 적용·실행한다 (예: 네트워크 프로파일 적용). 인자: <see cref="ItemArgument"/>.</summary>
    public const string Apply = "apply";

    /// <summary>새 항목. 인자: <see cref="CollectionArgument"/>(비우면 첫 컬렉션) + 필드 id 들.</summary>
    public const string Add = "add";

    /// <summary>항목을 고친다. 인자: <see cref="ItemArgument"/> + 바꿀 필드 id 들 (안 준 필드는 그대로).</summary>
    public const string Update = "update";

    /// <summary>항목을 지운다. 인자: <see cref="ItemArgument"/>.</summary>
    public const string Remove = "remove";

    /// <summary>항목을 복사해 새 항목을 만든다. 인자: <see cref="ItemArgument"/>.</summary>
    public const string Duplicate = "duplicate";

    public const string ItemArgument = "item";

    public const string CollectionArgument = "collection";
}

public sealed record LiveActionResult(bool Success, string? Message = null)
{
    public static LiveActionResult Ok(string? message = null) => new(true, message);

    public static LiveActionResult Fail(string message) => new(false, message);
}
