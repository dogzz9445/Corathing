using System.Globalization;

namespace Corathing.Contracts.Live;

/// <summary>
/// 값을 단위에 맞게 짧은 글자로 바꾼다. 위젯마다 표시 방식이 달라지지 않게 한곳에 둔다.
/// </summary>
public static class LiveValueFormatter
{
    private static readonly string[] ByteUnits = ["B", "KB", "MB", "GB", "TB", "PB"];

    /// <summary>
    /// "%" → "42%", "B" → "1.5 KB", "B/s" → "2.0 KB/s", "ms" → "120 ms", 그 외 단위는 값 뒤에 붙인다.
    /// <paramref name="decimals"/> 가 null 이면 크기에 따라 자동.
    /// </summary>
    public static string Format(LiveValue? value, string? unit = null, int? decimals = null)
    {
        if (value == null)
            return "-";
        if (!value.IsGood)
            return "!";
        if (value.Boolean != null)
            return value.Boolean.Value ? "OK" : "FAIL";
        if (value.Number == null)
            return value.Text ?? "";
        return FormatNumber(value.Number.Value, unit, decimals);
    }

    public static string FormatNumber(double number, string? unit = null, int? decimals = null)
    {
        if (double.IsNaN(number))
            return "-";
        switch (unit)
        {
            case "%":
                return Number(number, decimals ?? 0) + "%";
            case "B":
                return FormatBytes(number, decimals);
            case "B/s":
                return FormatBytes(number, decimals) + "/s";
            case null or "":
                return Number(number, decimals ?? AutoDecimals(number));
            default:
                return Number(number, decimals ?? AutoDecimals(number)) + " " + unit;
        }
    }

    /// <summary>
    /// 1024 단위로 줄여 쓴다. 예: 1536 → "1.5 KB", 3.2e9 → "3.0 GB".
    /// </summary>
    public static string FormatBytes(double bytes, int? decimals = null)
    {
        if (double.IsNaN(bytes))
            return "-";
        var unit = 0;
        var value = Math.Max(0, bytes);
        while (value >= 1024 && unit < ByteUnits.Length - 1)
        {
            value /= 1024;
            unit++;
        }
        var places = decimals ?? (unit == 0 || value >= 100 ? 0 : 1);
        return Number(value, places) + " " + ByteUnits[unit];
    }

    private static int AutoDecimals(double number)
    {
        var magnitude = Math.Abs(number);
        if (magnitude == 0 || magnitude >= 100 || Math.Abs(number - Math.Round(number)) < 1e-9)
            return 0;
        return magnitude >= 10 ? 1 : 2;
    }

    private static string Number(double number, int decimals)
        => Math.Round(number, Math.Clamp(decimals, 0, 6)).ToString("F" + Math.Clamp(decimals, 0, 6), CultureInfo.InvariantCulture);
}
