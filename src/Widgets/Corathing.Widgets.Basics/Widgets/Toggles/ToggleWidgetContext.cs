using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

using Corathing.Contracts.Attributes;
using Corathing.Contracts.Bases;
using Corathing.Contracts.DataContexts;
using Corathing.Contracts.Live;
using Corathing.Contracts.Services;
using Corathing.Widgets.Basics.Widgets.Lives;

using Microsoft.Extensions.DependencyInjection;

namespace Corathing.Widgets.Basics.Widgets.Toggles;

[EntryCoraWidget(
    contextType: typeof(ToggleWidgetContext),
    customSettingsType: typeof(ToggleOption),
    customSettingsContextType: typeof(ToggleOptionContext),
    name: "Create Toggle",
    description: "Shows and flips a true/false value of a live data source.",
    menuPath: "Default/Toggle",
    menuOrder: 0,
    visibleTitle: false,
    defaultColumnSpan: 2,
    defaultRowSpan: 1,
    minimumColumnSpan: 1,
    minimumRowSpan: 1
    )]
[EntryCoraWidgetName(ApplicationLanguage.en_US, "Toggle")]
[EntryCoraWidgetName(ApplicationLanguage.ko_KR, "토글")]
[EntryCoraWidgetDescription(ApplicationLanguage.en_US, "Shows and flips a true/false value of a live data source")]
[EntryCoraWidgetDescription(ApplicationLanguage.ko_KR, "실시간 데이터소스의 참거짓 값을 표시하고 바꿈")]
[EntryCoraWidgetDefaultTitle(ApplicationLanguage.en_US, "Toggle")]
[EntryCoraWidgetDefaultTitle(ApplicationLanguage.ko_KR, "토글")]
public partial class ToggleWidgetContext : LiveWidgetContext
{
    private ToggleOption _option = new();
    private LiveDataSourceContext? _dataSource;
    private LivePointInfo? _point;

    [ObservableProperty]
    private string _labelText = "";

    [ObservableProperty]
    private bool _isOn;

    /// <summary>
    /// 값을 아직 모르거나 읽지 못함.
    /// </summary>
    [ObservableProperty]
    private bool _isUnknown = true;

    [ObservableProperty]
    private string _stateText = "-";

    /// <summary>
    /// 누를 수 있음 (쓸 수 있는 포인트이고 데이터소스에 toggle 또는 set 액션이 있음). 아니면 표시등.
    /// </summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ToggleCommand))]
    private bool _canToggle;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ToggleCommand))]
    private bool _isBusy;

    [ObservableProperty]
    private string? _statusText;

    public override void OnStateChanged(WidgetState state)
    {
        if (state.CustomSettings is not ToggleOption option)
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
            ? points.FirstOrDefault(p => p.Kind == LiveValueKind.Boolean && p.Writable)
              ?? points.FirstOrDefault(p => p.Kind == LiveValueKind.Boolean)
            : points.FirstOrDefault(p => p.Id == _option.Point.Trim());

        var actions = _dataSource?.Actions ?? [];
        CanToggle = _point is { Writable: true }
            && actions.Any(a => a.Id is LiveActions.Toggle or LiveActions.Set);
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
        if (value == null || !value.IsGood || value.Boolean == null && value.Number == null)
        {
            SetUnknown(value?.Error);
            return;
        }

        // 숫자 포인트도 0 이 아니면 켜짐으로 본다.
        IsOn = value.Boolean ?? value.Number != 0;
        IsUnknown = false;
        StateText = IsOn ? _option.OnText : _option.OffText;
        if (!IsBusy)
            StatusText = null;
    }

    private void SetUnknown(string? reason)
    {
        IsUnknown = true;
        IsOn = false;
        StateText = "-";
        StatusText = reason;
    }

    private bool CanExecuteToggle() => CanToggle && !IsBusy;

    [RelayCommand(CanExecute = nameof(CanExecuteToggle))]
    private async Task ToggleAsync()
    {
        if (EditMode == true || _dataSource == null || _point == null)
            return;

        IsBusy = true;
        try
        {
            var result = _dataSource.Actions.Any(a => a.Id == LiveActions.Toggle)
                ? await _dataSource.InvokeAsync(LiveActions.Toggle,
                    new Dictionary<string, string> { [LiveActions.PointArgument] = _point.Id })
                : await _dataSource.InvokeAsync(LiveActions.Set,
                    new Dictionary<string, string>
                    {
                        [LiveActions.PointArgument] = _point.Id,
                        [LiveActions.ValueArgument] = IsOn ? "false" : "true",
                    });
            StatusText = result.Success ? null : result.Message;
        }
        finally
        {
            IsBusy = false;
            // 스위치는 눌린 순간 모양이 먼저 바뀐다. 실패했거나 값이 그대로면 실제 값으로 되돌린다.
            OnPropertyChanged(nameof(IsOn));
        }
    }
}
