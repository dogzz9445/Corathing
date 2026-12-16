namespace Corathing.Widgets.Basics.Widgets.Sliders;

// Windows/WPF 에 의존하지 않는다 (테스트 프로젝트가 이 파일을 링크해서 검증).

public static class SliderMath
{
    public const double DefaultMinimum = 0;
    public const double DefaultMaximum = 100;

    /// <summary>
    /// 슬라이더 범위. 한쪽만 있으면 폭 100 으로 메우고, 뒤집혔으면 바꾸고, 폭이 0 이면 1 을 준다.
    /// </summary>
    public static (double Minimum, double Maximum) Range(double? minimum, double? maximum)
    {
        double? min = minimum is { } a && double.IsFinite(a) ? a : null;
        double? max = maximum is { } b && double.IsFinite(b) ? b : null;
        return (min, max) switch
        {
            (null, null) => (DefaultMinimum, DefaultMaximum),
            ({ } lo, null) => (lo, lo + DefaultMaximum),
            (null, { } hi) => (hi > 0 ? 0 : hi - DefaultMaximum, hi),
            ({ } lo, { } hi) when lo < hi => (lo, hi),
            ({ } lo, { } hi) when lo > hi => (hi, lo),
            ({ } lo, _) => (lo, lo + 1),
        };
    }

    /// <summary>
    /// 범위 안으로 자르고 최솟값부터 step 단위로 맞춘다. step 이 0 이하면 자르기만 한다.
    /// 부동소수 찌꺼기(0.30000000000000004)는 step 의 자릿수로 반올림해서 없앤다.
    /// </summary>
    public static double Snap(double value, double minimum, double maximum, double step)
    {
        if (!double.IsFinite(value))
            value = minimum;
        value = Math.Clamp(value, minimum, maximum);
        if (step <= 0 || !double.IsFinite(step))
            return value;

        // 0.35 / 0.1 = 3.4999999999999996 같은 오차 때문에 가운데 값이 아래로 가지 않게, 먼저 자릿수를 줄이고 가운데는 올린다.
        var steps = Math.Round(Math.Round((value - minimum) / step, 9), MidpointRounding.AwayFromZero);
        var snapped = minimum + steps * step;
        if (snapped > maximum)
            snapped -= step;
        return Math.Round(snapped, Math.Max(Digits(step), Digits(minimum)));
    }

    private static int Digits(double number)
    {
        for (var digits = 0; digits < 12; digits++)
        {
            var scaled = number * Math.Pow(10, digits);
            if (Math.Abs(scaled - Math.Round(scaled)) < 1e-9)
                return digits;
        }
        return 12;
    }
}
