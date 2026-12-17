using System.Globalization;
using System.Windows.Threading;

using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

using Corathing.Contracts.Attributes;
using Corathing.Contracts.Bases;
using Corathing.Contracts.DataContexts;
using Corathing.Contracts.Live;
using Corathing.Contracts.Services;
using Corathing.Widgets.Basics.Widgets.Lives;

using Microsoft.Extensions.DependencyInjection;

namespace Corathing.Widgets.Basics.Widgets.Sliders;

[EntryCoraWidget(
    contextType: typeof(SliderWidgetContext),
    customSettingsType: typeof(SliderOption),
    customSettingsContextType: typeof(SliderOptionContext),
    name: "Create Slider",
    description: "Shows and changes a number of a live data source.",
    menuPath: "Default/Slider",
    menuOrder: 0,
    visibleTitle: false,
    defaultColumnSpan: 3,
    defaultRowSpan: 1,
    minimumColumnSpan: 2,
    minimumRowSpan: 1
    )]
[EntryCoraWidgetName(ApplicationLanguage.en_US, "Slider")]
[EntryCoraWidgetName(ApplicationLanguage.ko_KR, "슬라이더")]
[EntryCoraWidgetDescription(ApplicationLanguage.en_US, "Shows and changes a number of a live data source")]
[EntryCoraWidgetDescription(ApplicationLanguage.ko_KR, "실시간 데이터소스의 숫자 값을 표시하고 바꿈")]
[EntryCoraWidgetDefaultTitle(ApplicationLanguage.en_US, "Slider")]
[EntryCoraWidgetDefaultTitle(ApplicationLanguage.ko_KR, "슬라이더")]
public partial class SliderWidgetContext : LiveWidgetContext
{
    /// <summary>
    /// 움직임이 멈추고 이만큼 지나면 값을 보낸다. 끄는 동안 값을 계속 보내지 않으려고.
    /// </summary>
    private static readonly TimeSpan CommitDelay = TimeSpan.FromMilliseconds(300);

    private SliderOption _option = new();
    private LiveDataSourceContext? _dataSource;
    private LivePointInfo? _point;
    private DispatcherTimer? _commitTimer;
    private bool _applyingFromSource;

    [ObservableProperty]
    private string _labelText = "";

    [ObservableProperty]
    private double _minimum;

    [ObservableProperty]
    private double _maximum = 100;

    [ObservableProperty]
    private double _step = 1;

    [ObservableProperty]
    private double _sliderValue;

    [ObservableProperty]
    private string _valueText = "-";

    [ObservableProperty]
    private bool _isUnknown = true;

    /// <summary>
    /// 쓸 수 있는 숫자 포인트이고 데이터소스에 <c>set</c> 액션이 있음.
    /// </summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(StepUpCommand), nameof(StepDownCommand))]
    private bool _canSet;

    [ObservableProperty]
    private string? _statusText;

    /// <summary>
    /// 사용자가 움직였고 아직 보내지 않은 값이 있음. 그동안 들어오는 값으로 손잡이를 옮기지 않는다.
    /// </summary>
    private bool HasPendingChange => _commitTimer?.IsEnabled == true;

    public override void OnStateChanged(WidgetState state)
    {
        if (state.CustomSettings is not SliderOption option)
            return;
        _option = option;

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
        ResolvePoint();
        Resubscribe();
        Refresh();
    }

    public override void OnDestroy()
    {
        base.OnDestroy();
        _commitTimer?.Stop();
        if (_dataSource != null)
            _dataSource.PointsChanged -= OnPointsChanged;
    }

    protected override IDisposable? CreateSubscription()
        => _dataSource == null || _point == null ? null : _dataSource.Subscribe(_point.Id, _ => Refresh());

    private void OnPointsChanged(object? sender, EventArgs e)
    {
        ResolvePoint();
        Resubscribe();
        Refresh();
    }

    private void ResolvePoint()
    {
        var points = _dataSource?.Points ?? [];
        _point = string.IsNullOrWhiteSpace(_option.Point)
            ? points.FirstOrDefault(p => p.Kind == LiveValueKind.Number && p.Writable)
              ?? points.FirstOrDefault(p => p.Kind == LiveValueKind.Number)
            : points.FirstOrDefault(p => p.Id == _option.Point.Trim());

        CanSet = _point is { Writable: true }
            && (_dataSource?.Actions ?? []).Any(a => a.Id == LiveActions.Set);

        var (minimum, maximum) = SliderMath.Range(
            _option.Minimum ?? _point?.Minimum, _option.Maximum ?? _point?.Maximum);
        Minimum = minimum;
        Maximum = maximum;
        Step = _option.Step > 0 ? _option.Step : (maximum - minimum) / 100;
    }

    private void Refresh()
    {
        LabelText = !string.IsNullOrWhiteSpace(_option.Label) ? _option.Label : _point?.Name ?? _option.Point ?? "";

        if (_dataSource == null || _point == null)
        {
            SetUnknown(_dataSource == null
                ? "No data source selected."
                : $"No point '{_option.Point}'. Points: {string.Join(", ", _dataSource.Points.Select(p => p.Id))}");
            return;
        }

        var value = _dataSource.GetLatest(_point.Id);
        if (value is not { IsGood: true, Number: { } number })
        {
            SetUnknown(value?.Error);
            return;
        }

        IsUnknown = false;
        if (!HasPendingChange)
        {
            _applyingFromSource = true;
            try
            {
                SliderValue = number;
            }
            finally
            {
                _applyingFromSource = false;
            }
            ValueText = Format(number);
        }
    }

    private void SetUnknown(string? reason)
    {
        IsUnknown = true;
        ValueText = "-";
        StatusText = reason;
    }

    partial void OnSliderValueChanged(double value)
    {
        if (_applyingFromSource)
            return;
        ValueText = Format(SliderMath.Snap(value, Minimum, Maximum, _option.Step));
        if (!CanSet || EditMode == true)
            return;

        _commitTimer ??= CreateCommitTimer();
        _commitTimer.Stop();
        _commitTimer.Start();
    }

    private DispatcherTimer CreateCommitTimer()
    {
        var timer = new DispatcherTimer { Interval = CommitDelay };
        timer.Tick += async (_, _) =>
        {
            timer.Stop();
            await CommitAsync(SliderValue);
        };
        return timer;
    }

    private bool CanStep() => CanSet;

    [RelayCommand(CanExecute = nameof(CanStep))]
    private void StepUp() => SliderValue = Math.Min(Maximum, SliderValue + Step);

    [RelayCommand(CanExecute = nameof(CanStep))]
    private void StepDown() => SliderValue = Math.Max(Minimum, SliderValue - Step);

    private async Task CommitAsync(double raw)
    {
        if (_dataSource == null || _point == null)
            return;

        var value = SliderMath.Snap(raw, Minimum, Maximum, _option.Step);
        var result = await _dataSource.InvokeAsync(LiveActions.Set, new Dictionary<string, string>
        {
            [LiveActions.PointArgument] = _point.Id,
            [LiveActions.ValueArgument] = value.ToString("R", CultureInfo.InvariantCulture),
        });
        StatusText = result.Success ? null : result.Message;
        // 실패했거나 데이터소스가 다른 값으로 맞췄으면 실제 값으로 되돌린다.
        Refresh();
    }

    private string Format(double number) => LiveValueFormatter.FormatNumber(number, _point?.Unit, _option.Decimals);
}
