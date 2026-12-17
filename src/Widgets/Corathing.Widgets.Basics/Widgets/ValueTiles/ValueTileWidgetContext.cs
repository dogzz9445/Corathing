using CommunityToolkit.Mvvm.ComponentModel;

using Corathing.Contracts.Attributes;
using Corathing.Contracts.Bases;
using Corathing.Contracts.DataContexts;
using Corathing.Contracts.Live;
using Corathing.Contracts.Services;
using Corathing.Widgets.Basics.Widgets.Lives;

using Microsoft.Extensions.DependencyInjection;

namespace Corathing.Widgets.Basics.Widgets.ValueTiles;

public enum ValueLevel
{
    /// <summary>아직 값이 없음.</summary>
    Empty,
    Normal,
    Warning,
    Critical,
    /// <summary>값을 읽지 못함.</summary>
    Error,
}

[EntryCoraWidget(
    contextType: typeof(ValueTileWidgetContext),
    customSettingsType: typeof(ValueTileOption),
    customSettingsContextType: typeof(ValueTileOptionContext),
    name: "Create Value Tile",
    description: "Shows one value from a live data source in large type.",
    menuPath: "Default/Value Tile",
    menuOrder: 0,
    defaultColumnSpan: 2,
    defaultRowSpan: 2,
    minimumColumnSpan: 1,
    minimumRowSpan: 1
    )]
[EntryCoraWidgetName(ApplicationLanguage.en_US, "Value Tile")]
[EntryCoraWidgetName(ApplicationLanguage.ko_KR, "값 타일")]
[EntryCoraWidgetDescription(ApplicationLanguage.en_US, "Shows one value from a live data source in large type")]
[EntryCoraWidgetDescription(ApplicationLanguage.ko_KR, "실시간 데이터소스의 값 하나를 크게 표시")]
[EntryCoraWidgetDefaultTitle(ApplicationLanguage.en_US, "Value")]
[EntryCoraWidgetDefaultTitle(ApplicationLanguage.ko_KR, "값")]
public partial class ValueTileWidgetContext : LiveWidgetContext
{
    private ValueTileOption _option = new();
    private LiveDataSourceContext? _dataSource;

    [ObservableProperty]
    private string _labelText = "";

    [ObservableProperty]
    private string _valueText = "-";

    [ObservableProperty]
    private string? _errorText;

    [ObservableProperty]
    private ValueLevel _level = ValueLevel.Empty;

    [ObservableProperty]
    private bool _showGraph = true;

    [ObservableProperty]
    private double[]? _history;

    [ObservableProperty]
    private double _graphMinimum = double.NaN;

    [ObservableProperty]
    private double _graphMaximum = double.NaN;

    [ObservableProperty]
    private int _graphCapacity;

    public override void OnStateChanged(WidgetState state)
    {
        if (state.CustomSettings is not ValueTileOption option)
            return;
        _option = option;
        ShowGraph = option.ShowGraph;

        var dataSource = _services?.GetRequiredService<IDataSourceService>()
            .GetDataSourceContext<LiveDataSourceContext>(option.DataSourceId);
        if (!ReferenceEquals(dataSource, _dataSource))
        {
            if (_dataSource != null)
                _dataSource.PointsChanged -= OnPointsChanged;
            _dataSource = dataSource;
            if (_dataSource != null)
                _dataSource.PointsChanged += OnPointsChanged;
        }
        Resubscribe();
        Refresh();
    }

    public override void OnDestroy()
    {
        base.OnDestroy();
        if (_dataSource != null)
            _dataSource.PointsChanged -= OnPointsChanged;
    }

    protected override IDisposable? CreateSubscription()
    {
        var pointId = ResolvePoint()?.Id;
        return _dataSource == null || pointId == null ? null : _dataSource.Subscribe(pointId, _ => Refresh());
    }

    // 포인트가 나중에 생기는 경우(드라이브 등) 그때 구독을 다시 잡는다.
    private void OnPointsChanged(object? sender, EventArgs e)
    {
        Resubscribe();
        Refresh();
    }

    private LivePointInfo? ResolvePoint()
    {
        if (_dataSource == null)
            return null;
        return string.IsNullOrWhiteSpace(_option.Point)
            ? _dataSource.Points.FirstOrDefault()
            : _dataSource.Points.FirstOrDefault(p => p.Id == _option.Point.Trim());
    }

    private void Refresh()
    {
        var point = ResolvePoint();
        if (_dataSource == null)
        {
            Show(_option.Label ?? "", "-", ValueLevel.Error, "No data source selected.");
            return;
        }
        if (point == null)
        {
            Show(_option.Label ?? _option.Point ?? "", "-", ValueLevel.Error,
                $"'{_dataSource.Name}' has no point '{_option.Point}'. Points: {string.Join(", ", _dataSource.Points.Select(p => p.Id))}");
            return;
        }

        var unit = string.IsNullOrWhiteSpace(_option.Unit) ? point.Unit : _option.Unit;
        var value = _dataSource.GetLatest(point.Id);
        var label = string.IsNullOrWhiteSpace(_option.Label) ? point.Name : _option.Label;

        GraphCapacity = _dataSource.HistoryCapacity;
        GraphMinimum = point.Minimum ?? 0;
        GraphMaximum = point.Maximum ?? double.NaN;
        History = _dataSource.GetNumberHistory(point.Id);

        if (value == null)
            Show(label, "-", ValueLevel.Empty, null);
        else if (!value.IsGood)
            Show(label, "!", ValueLevel.Error, value.Error);
        else
            Show(label, LiveValueFormatter.Format(value, unit, _option.Decimals), LevelOf(value), null);
    }

    private void Show(string label, string value, ValueLevel level, string? error)
    {
        LabelText = label;
        ValueText = value;
        Level = level;
        ErrorText = error;
    }

    private ValueLevel LevelOf(LiveValue value)
    {
        if (value.Boolean != null)
            return value.Boolean.Value ? ValueLevel.Normal : ValueLevel.Critical;
        if (value.Number is not { } number)
            return ValueLevel.Normal;

        bool Crossed(double? threshold) => threshold is { } t && (_option.AlertWhenBelow ? number <= t : number >= t);
        if (Crossed(_option.CriticalAt))
            return ValueLevel.Critical;
        if (Crossed(_option.WarningAt))
            return ValueLevel.Warning;
        return ValueLevel.Normal;
    }
}
