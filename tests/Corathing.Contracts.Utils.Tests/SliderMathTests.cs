using Corathing.Widgets.Basics.Widgets.Sliders;

namespace Corathing.Contracts.Utils.Tests;

public class SliderMathTests
{
    [Theory]
    [InlineData(null, null, 0, 100)]
    [InlineData(10.0, null, 10, 110)]
    [InlineData(null, 30.0, 0, 30)]
    [InlineData(null, -5.0, -105, -5)]
    [InlineData(5.0, 1.0, 1, 5)]
    [InlineData(3.0, 3.0, 3, 4)]
    [InlineData(double.NaN, double.PositiveInfinity, 0, 100)]
    public void Range_fills_missing_and_broken_bounds(double? minimum, double? maximum, double expectedMin, double expectedMax)
    {
        Assert.Equal((expectedMin, expectedMax), SliderMath.Range(minimum, maximum));
    }

    [Theory]
    [InlineData(0.31, 0, 1, 0.1, 0.3)]
    [InlineData(0.35, 0, 1, 0.1, 0.4)]
    [InlineData(7.4, 0.5, 10, 2, 6.5)]
    [InlineData(7.5, 0.5, 10, 2, 8.5)]
    [InlineData(9.9, 0, 10, 3, 9)]
    [InlineData(-4, 0, 10, 1, 0)]
    [InlineData(12, 0, 10, 1, 10)]
    [InlineData(3.14159, 0, 10, 0, 3.14159)]
    [InlineData(double.NaN, 2, 10, 1, 2)]
    public void Snap_clamps_and_rounds_to_step_from_minimum(double value, double minimum, double maximum, double step, double expected)
    {
        Assert.Equal(expected, SliderMath.Snap(value, minimum, maximum, step));
    }
}
