using System.Collections.ObjectModel;
using System.ComponentModel;

using CommunityToolkit.Mvvm.ComponentModel;

using Corathing.Contracts.DataContexts;
using Corathing.Contracts.Live;
using Corathing.Widgets.Basics.DataSources.Lives;

namespace Corathing.Widgets.Basics.Widgets.Toggles;

public partial class ToggleOptionContext : CustomSettingsContext
{
    [ObservableProperty]
    private LiveDataSourceSelector? _dataSourceSelector;

    /// <summary>
    /// 고른 데이터소스의 참거짓 포인트.
    /// </summary>
    public ObservableCollection<LivePointInfo> Points { get; } = new();

    [ObservableProperty]
    private string? _point;

    [ObservableProperty]
    private string? _label;

    [ObservableProperty]
    private string _onText = "ON";

    [ObservableProperty]
    private string _offText = "OFF";

    protected override void OnCreate(object? defaultOption)
    {
        if (defaultOption is not ToggleOption option)
            throw new ArgumentException($"Not a valid type for CustomSettings {nameof(ToggleOption)}");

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
        if (CustomSettings is not ToggleOption option)
            throw new ArgumentException($"Not a valid type for CustomSettings {nameof(ToggleOption)}");

        option.DataSourceId = DataSourceSelector?.SelectedDataSourceContext?.DataSourceId;
        option.Point = string.IsNullOrWhiteSpace(Point) ? null : Point.Trim();
        option.Label = string.IsNullOrWhiteSpace(Label) ? null : Label.Trim();
        option.OnText = string.IsNullOrWhiteSpace(OnText) ? "ON" : OnText.Trim();
        option.OffText = string.IsNullOrWhiteSpace(OffText) ? "OFF" : OffText.Trim();
        CustomSettings = option;
    }

    protected override void OnSettingsChanged(object? option)
    {
        if (option is not ToggleOption toggleOption)
            throw new ArgumentException($"Not a valid type for CustomSettings {nameof(ToggleOption)}");

        DataSourceSelector?.Select(toggleOption.DataSourceId);
        Point = toggleOption.Point;
        Label = toggleOption.Label;
        OnText = toggleOption.OnText;
        OffText = toggleOption.OffText;
    }

    private void LoadPoints()
    {
        Points.Clear();
        foreach (var point in DataSourceSelector?.SelectedDataSourceContext?.Points ?? [])
        {
            if (point.Kind == LiveValueKind.Boolean)
                Points.Add(point);
        }
    }
}
