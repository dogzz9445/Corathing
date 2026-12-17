using System.Collections.Generic;
using System.Windows;
using System.Windows.Media;

namespace Corathing.UI.WPF.Controls.Sparklines;

/// <summary>
/// 값 목록을 작은 선 그래프로 그린다. 축·눈금 없이 추이만 보여주는 용도.
/// <para>
/// <see cref="Values"/> 는 오래된 값부터 최신 값 순서. 컬렉션 내용이 아니라 참조가 바뀔 때 다시 그리므로,
/// 갱신할 때마다 새 배열을 넘긴다.
/// </para>
/// </summary>
public class Sparkline : FrameworkElement
{
    public static readonly DependencyProperty ValuesProperty =
        DependencyProperty.Register(
            nameof(Values),
            typeof(IReadOnlyList<double>),
            typeof(Sparkline),
            new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    /// <summary>
    /// 세로 축 최댓값. <see cref="double.NaN"/> 이면 값 중 최댓값(0 이면 1)을 쓴다.
    /// </summary>
    public static readonly DependencyProperty MaximumProperty =
        DependencyProperty.Register(
            nameof(Maximum),
            typeof(double),
            typeof(Sparkline),
            new FrameworkPropertyMetadata(double.NaN, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty MinimumProperty =
        DependencyProperty.Register(
            nameof(Minimum),
            typeof(double),
            typeof(Sparkline),
            new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender));

    /// <summary>
    /// 가로로 몇 칸을 그릴지. 0 이면 값 개수에 맞춘다. 값이 적을 때 오른쪽부터 채우려면 이력 길이를 넣는다.
    /// </summary>
    public static readonly DependencyProperty CapacityProperty =
        DependencyProperty.Register(
            nameof(Capacity),
            typeof(int),
            typeof(Sparkline),
            new FrameworkPropertyMetadata(0, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty StrokeProperty =
        DependencyProperty.Register(
            nameof(Stroke),
            typeof(Brush),
            typeof(Sparkline),
            new FrameworkPropertyMetadata(Brushes.DeepSkyBlue, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty StrokeThicknessProperty =
        DependencyProperty.Register(
            nameof(StrokeThickness),
            typeof(double),
            typeof(Sparkline),
            new FrameworkPropertyMetadata(1.5, FrameworkPropertyMetadataOptions.AffectsRender));

    /// <summary>
    /// 선 아래 영역을 채울 브러시. null 이면 채우지 않는다.
    /// </summary>
    public static readonly DependencyProperty FillProperty =
        DependencyProperty.Register(
            nameof(Fill),
            typeof(Brush),
            typeof(Sparkline),
            new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    public IReadOnlyList<double>? Values
    {
        get => (IReadOnlyList<double>?)GetValue(ValuesProperty);
        set => SetValue(ValuesProperty, value);
    }

    public double Maximum
    {
        get => (double)GetValue(MaximumProperty);
        set => SetValue(MaximumProperty, value);
    }

    public double Minimum
    {
        get => (double)GetValue(MinimumProperty);
        set => SetValue(MinimumProperty, value);
    }

    public int Capacity
    {
        get => (int)GetValue(CapacityProperty);
        set => SetValue(CapacityProperty, value);
    }

    public Brush? Stroke
    {
        get => (Brush?)GetValue(StrokeProperty);
        set => SetValue(StrokeProperty, value);
    }

    public double StrokeThickness
    {
        get => (double)GetValue(StrokeThicknessProperty);
        set => SetValue(StrokeThicknessProperty, value);
    }

    public Brush? Fill
    {
        get => (Brush?)GetValue(FillProperty);
        set => SetValue(FillProperty, value);
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        // 남는 공간을 다 쓰되, 무한대로 측정되면 작은 기본 크기.
        return new Size(
            double.IsInfinity(availableSize.Width) ? 60 : 0,
            double.IsInfinity(availableSize.Height) ? 16 : 0);
    }

    protected override void OnRender(DrawingContext drawingContext)
    {
        var values = Values;
        var width = ActualWidth;
        var height = ActualHeight;
        if (values == null || values.Count == 0 || width <= 0 || height <= 0)
            return;

        var minimum = Minimum;
        var maximum = Maximum;
        if (double.IsNaN(maximum))
        {
            maximum = minimum;
            foreach (var value in values)
            {
                if (!double.IsNaN(value) && value > maximum)
                    maximum = value;
            }
            if (maximum <= minimum)
                maximum = minimum + 1;
        }
        var range = maximum - minimum;
        if (range <= 0)
            return;

        var thickness = StrokeThickness;
        var top = thickness / 2;
        var drawableHeight = Math.Max(0, height - thickness);

        var slots = Math.Max(Capacity, values.Count);
        var step = slots > 1 ? width / (slots - 1) : 0;
        var offset = slots - values.Count;

        double X(int index) => slots > 1 ? (offset + index) * step : width / 2;
        double Y(double value)
        {
            if (double.IsNaN(value))
                value = minimum;
            var ratio = Math.Clamp((value - minimum) / range, 0, 1);
            return top + drawableHeight * (1 - ratio);
        }

        var line = new StreamGeometry();
        using (var context = line.Open())
        {
            context.BeginFigure(new Point(X(0), Y(values[0])), false, false);
            for (var i = 1; i < values.Count; i++)
                context.LineTo(new Point(X(i), Y(values[i])), true, true);
        }
        line.Freeze();

        var fill = Fill;
        if (fill != null && values.Count > 1)
        {
            var area = new StreamGeometry();
            using (var context = area.Open())
            {
                context.BeginFigure(new Point(X(0), height), true, true);
                for (var i = 0; i < values.Count; i++)
                    context.LineTo(new Point(X(i), Y(values[i])), true, true);
                context.LineTo(new Point(X(values.Count - 1), height), true, true);
            }
            area.Freeze();
            drawingContext.DrawGeometry(fill, null, area);
        }

        var stroke = Stroke;
        if (stroke != null && thickness > 0)
        {
            var pen = new Pen(stroke, thickness)
            {
                LineJoin = PenLineJoin.Round,
                StartLineCap = PenLineCap.Round,
                EndLineCap = PenLineCap.Round,
            };
            pen.Freeze();
            drawingContext.DrawGeometry(null, pen, line);
        }
    }
}
