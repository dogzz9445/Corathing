using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;

using CommunityToolkit.Mvvm.ComponentModel;

using Corathing.Contracts.DataContexts;
using Corathing.Contracts.Live;
using Corathing.Widgets.Basics.DataSources.Lives;

namespace Corathing.Widgets.Basics.Widgets.Sliders;

public partial class SliderOptionContext : CustomSettingsContext
{
    [ObservableProperty]
    private LiveDataSourceSelector? _dataSourceSelector;

    /// <summary>
    /// 고른 데이터소스의 숫자 포인트.
    /// </summary>
    public ObservableCollection<LivePointInfo> Points { get; } = new();

    [ObservableProperty]
    private string? _point;

    [ObservableProperty]
    private string? _label;

    // 빈 칸을 허용하려고 글자로 받는다.
    [ObservableProperty]
    private string? _minimum;

    [ObservableProperty]
    private string? _maximum;

    [ObservableProperty]
    private string? _step;

    [ObservableProperty]
    private string? _decimals;

    protected override void OnCreate(object? defaultOption)
    {
        if (defaultOption is not SliderOption option)
            throw new ArgumentException($"Not a valid type for CustomSettings {nameof(SliderOption)}");

        DataSourceSelector = new LiveDataSourceSelector(Services!);
        DataSourceSelector.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(DataSourceSelector.SelectedDataSourceContext))
                LoadPoints();
            OnPropertyChanged(new PropertyChangedEventArgs(nameof(DataSourceSelector)));
        };
        CustomSettings = option;
    }

    protected override void OnContextChanged()
    {
        if (CustomSettings is not SliderOption option)
            throw new ArgumentException($"Not a valid type for CustomSettings {nameof(SliderOption)}");

        option.DataSourceId = DataSourceSelector?.SelectedDataSourceContext?.DataSourceId;
        option.Point = Blank(Point);
        option.Label = Blank(Label);
        option.Minimum = ParseNumber(Minimum);
        option.Maximum = ParseNumber(Maximum);
        option.Step = ParseNumber(Step) ?? 1;
        option.Decimals = int.TryParse(Decimals, NumberStyles.Integer, CultureInfo.InvariantCulture, out var decimals)
            ? Math.Clamp(decimals, 0, 6) : null;
        CustomSettings = option;
    }

    protected override void OnSettingsChanged(object? option)
    {
        if (option is not SliderOption sliderOption)
            throw new ArgumentException($"Not a valid type for CustomSettings {nameof(SliderOption)}");

        DataSourceSelector?.Select(sliderOption.DataSourceId);
        Point = sliderOption.Point;
        Label = sliderOption.Label;
        Minimum = sliderOption.Minimum?.ToString(CultureInfo.InvariantCulture);
        Maximum = sliderOption.Maximum?.ToString(CultureInfo.InvariantCulture);
        Step = sliderOption.Step.ToString(CultureInfo.InvariantCulture);
        Decimals = sliderOption.Decimals?.ToString(CultureInfo.InvariantCulture);
    }

    private void LoadPoints()
    {
        Points.Clear();
        foreach (var point in DataSourceSelector?.SelectedDataSourceContext?.Points ?? [])
        {
            if (point.Kind == LiveValueKind.Number)
                Points.Add(point);
        }
    }

    private static string? Blank(string? text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();

    private static double? ParseNumber(string? text)
        => double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var number) && double.IsFinite(number)
            ? number : null;
}
