using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;

using CommunityToolkit.Mvvm.ComponentModel;

using Corathing.Contracts.DataContexts;
using Corathing.Contracts.Live;
using Corathing.Widgets.Basics.DataSources.Lives;

namespace Corathing.Widgets.Basics.Widgets.ValueTiles;

public partial class ValueTileOptionContext : CustomSettingsContext
{
    [ObservableProperty]
    private LiveDataSourceSelector? _dataSourceSelector;

    /// <summary>
    /// 고른 데이터소스의 포인트. 아직 측정 전이라 없는 포인트(드라이브 등)는 직접 입력할 수 있다.
    /// </summary>
    public ObservableCollection<LivePointInfo> Points { get; } = new();

    [ObservableProperty]
    private string? _point;

    [ObservableProperty]
    private string? _label;

    [ObservableProperty]
    private string? _unit;

    // 빈 칸을 허용하려고 글자로 받는다.
    [ObservableProperty]
    private string? _decimals;

    [ObservableProperty]
    private string? _warningAt;

    [ObservableProperty]
    private string? _criticalAt;

    [ObservableProperty]
    private bool _alertWhenBelow;

    [ObservableProperty]
    private bool _showGraph;

    protected override void OnCreate(object? defaultOption)
    {
        if (defaultOption is not ValueTileOption option)
            throw new ArgumentException($"Not a valid type for CustomSettings {nameof(ValueTileOption)}");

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
        if (CustomSettings is not ValueTileOption option)
            throw new ArgumentException($"Not a valid type for CustomSettings {nameof(ValueTileOption)}");

        option.DataSourceId = DataSourceSelector?.SelectedDataSourceContext?.DataSourceId;
        option.Point = Blank(Point);
        option.Label = Blank(Label);
        option.Unit = Blank(Unit);
        option.Decimals = int.TryParse(Decimals, NumberStyles.Integer, CultureInfo.InvariantCulture, out var decimals)
            ? Math.Clamp(decimals, 0, 6) : null;
        option.WarningAt = ParseNumber(WarningAt);
        option.CriticalAt = ParseNumber(CriticalAt);
        option.AlertWhenBelow = AlertWhenBelow;
        option.ShowGraph = ShowGraph;
        CustomSettings = option;
    }

    protected override void OnSettingsChanged(object? option)
    {
        if (option is not ValueTileOption valueTileOption)
            throw new ArgumentException($"Not a valid type for CustomSettings {nameof(ValueTileOption)}");

        DataSourceSelector?.Select(valueTileOption.DataSourceId);
        Point = valueTileOption.Point;
        Label = valueTileOption.Label;
        Unit = valueTileOption.Unit;
        Decimals = valueTileOption.Decimals?.ToString(CultureInfo.InvariantCulture);
        WarningAt = valueTileOption.WarningAt?.ToString(CultureInfo.InvariantCulture);
        CriticalAt = valueTileOption.CriticalAt?.ToString(CultureInfo.InvariantCulture);
        AlertWhenBelow = valueTileOption.AlertWhenBelow;
        ShowGraph = valueTileOption.ShowGraph;
    }

    private void LoadPoints()
    {
        Points.Clear();
        foreach (var point in DataSourceSelector?.SelectedDataSourceContext?.Points ?? [])
            Points.Add(point);
    }

    private static string? Blank(string? text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();

    private static double? ParseNumber(string? text)
        => double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var number) ? number : null;
}
