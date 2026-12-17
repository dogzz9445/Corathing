using System.Collections.ObjectModel;

using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

using Corathing.Contracts.Attributes;
using Corathing.Contracts.Bases;
using Corathing.Contracts.DataContexts;
using Corathing.Contracts.Live;
using Corathing.Contracts.Services;
using Corathing.Widgets.Basics.Widgets.Lives;

using Microsoft.Extensions.DependencyInjection;

namespace Corathing.Widgets.Basics.Widgets.TextInputs;

/// <summary>
/// 기록 한 줄.
/// </summary>
public sealed record TextLogLine(DateTimeOffset Time, string PointId, string PointName, string Text, bool IsError)
{
    public string TimeText => Time.ToLocalTime().ToString("HH:mm:ss");
}

[EntryCoraWidget(
    contextType: typeof(TextInputWidgetContext),
    customSettingsType: typeof(TextInputOption),
    customSettingsContextType: typeof(TextInputOptionContext),
    name: "Create Text Input",
    description: "Sends typed text to a live data source and shows what comes back.",
    menuPath: "Default/Text Input",
    menuOrder: 0,
    visibleTitle: true,
    defaultColumnSpan: 4,
    defaultRowSpan: 3,
    minimumColumnSpan: 2,
    minimumRowSpan: 1
    )]
[EntryCoraWidgetName(ApplicationLanguage.en_US, "Text Input")]
[EntryCoraWidgetName(ApplicationLanguage.ko_KR, "입력창")]
[EntryCoraWidgetDescription(ApplicationLanguage.en_US, "Sends typed text to a live data source and shows what comes back")]
[EntryCoraWidgetDescription(ApplicationLanguage.ko_KR, "입력한 글자를 실시간 데이터소스로 보내고 돌아온 것을 보여줌")]
[EntryCoraWidgetDefaultTitle(ApplicationLanguage.en_US, "Terminal")]
[EntryCoraWidgetDefaultTitle(ApplicationLanguage.ko_KR, "터미널")]
public partial class TextInputWidgetContext : LiveWidgetContext
{
    private const int MaximumInputHistory = 50;

    private TextInputOption _option = new();
    private LiveDataSourceContext? _dataSource;
    private string? _actionId;
    private LivePointInfo? _point;
    private HashSet<string> _logPoints = new(StringComparer.Ordinal);
    private bool _subscribing;
    private readonly List<string> _inputHistory = new();
    private int _historyIndex;

    public ObservableCollection<TextLogLine> LogLines { get; } = new();

    [ObservableProperty]
    private string _labelText = "";

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SendCommand))]
    private string? _inputText;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SendCommand))]
    private bool _canSend;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SendCommand))]
    private bool _isBusy;

    [ObservableProperty]
    private bool _showLog = true;

    [ObservableProperty]
    private string? _statusText;

    public override void OnStateChanged(WidgetState state)
    {
        if (state.CustomSettings is not TextInputOption option)
            return;
        _option = option;
        ShowLog = option.ShowLog;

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
        Resolve();
        Resubscribe();
    }

    public override void OnDestroy()
    {
        base.OnDestroy();
        if (_dataSource != null)
            _dataSource.PointsChanged -= OnPointsChanged;
    }

    private void OnPointsChanged(object? sender, EventArgs e)
    {
        Resolve();
        Resubscribe();
    }

    private void Resolve()
    {
        var points = _dataSource?.Points ?? [];
        var actions = _dataSource?.Actions ?? [];

        _actionId = !string.IsNullOrWhiteSpace(_option.Action)
            ? _option.Action.Trim()
            : actions.Any(a => a.Id == "send") ? "send"
            : actions.Any(a => a.Id == LiveActions.Set) ? LiveActions.Set
            : null;

        _point = !string.IsNullOrWhiteSpace(_option.Point)
            ? points.FirstOrDefault(p => p.Id == _option.Point.Trim())
            : _actionId == LiveActions.Set ? points.FirstOrDefault(p => p.Kind == LiveValueKind.Text && p.Writable) : null;

        _logPoints = _option.LogPoints is { Count: > 0 }
            ? _option.LogPoints.Select(p => p.Trim()).ToHashSet(StringComparer.Ordinal)
            : points.Any(p => p.Id == "received") || points.Any(p => p.Id == "sent")
                ? new HashSet<string>(["received", "sent"], StringComparer.Ordinal)
                : _point != null ? new HashSet<string>([_point.Id], StringComparer.Ordinal) : new(StringComparer.Ordinal);

        LabelText = _option.Label ?? "";
        CanSend = _dataSource != null && _actionId != null && actions.Any(a => a.Id == _actionId)
            && (_actionId != LiveActions.Set || _point != null);
        StatusText = _dataSource == null ? "No data source selected."
            : _actionId == null || !actions.Any(a => a.Id == _actionId)
                ? $"No action '{_actionId ?? "send"}'. Actions: {string.Join(", ", actions.Select(a => a.Id))}"
            : _actionId == LiveActions.Set && _point == null ? "Choose a text point to set."
            : null;
    }

    protected override IDisposable? CreateSubscription()
    {
        if (_dataSource == null)
        {
            LogLines.Clear();
            return null;
        }

        // 구독하면 최근 값이 다시 오는데, 기록은 이력에서 새로 만들므로 그동안 오는 알림은 버린다.
        _subscribing = true;
        IDisposable subscription;
        try
        {
            subscription = _dataSource.Subscribe(null, OnUpdate);
        }
        finally
        {
            _subscribing = false;
        }
        RebuildLog();
        return subscription;
    }

    private void RebuildLog()
    {
        LogLines.Clear();
        if (_dataSource == null)
            return;
        var lines = _logPoints
            .SelectMany(id => _dataSource.GetHistory(id).Select(value => ToLine(id, value)))
            .OrderBy(line => line.Time)
            .TakeLast(MaxLines);
        foreach (var line in lines)
            LogLines.Add(line);
    }

    private void OnUpdate(LivePointUpdate update)
    {
        if (_subscribing || !_logPoints.Contains(update.PointId))
            return;
        LogLines.Add(ToLine(update.PointId, update.Value));
        while (LogLines.Count > MaxLines)
            LogLines.RemoveAt(0);
    }

    private int MaxLines => Math.Clamp(_option.MaxLines, 10, 5_000);

    private TextLogLine ToLine(string pointId, LiveValue value)
    {
        var name = _dataSource?.Points.FirstOrDefault(p => p.Id == pointId)?.Name ?? pointId;
        return value.IsGood
            ? new TextLogLine(value.Time, pointId, name, LiveValueFormatter.Format(value), false)
            : new TextLogLine(value.Time, pointId, name, value.Error ?? "error", true);
    }

    private bool CanExecuteSend() => CanSend && !IsBusy && !string.IsNullOrEmpty(InputText);

    [RelayCommand(CanExecute = nameof(CanExecuteSend))]
    private async Task SendAsync()
    {
        if (EditMode == true || _dataSource == null || _actionId == null)
            return;

        var text = InputText ?? "";
        var arguments = new Dictionary<string, string> { [LiveActions.ValueArgument] = text };
        if (_point != null)
            arguments[LiveActions.PointArgument] = _point.Id;

        IsBusy = true;
        try
        {
            var result = await _dataSource.InvokeAsync(_actionId, arguments);
            StatusText = result.Success ? null : result.Message;
            if (result.Success)
            {
                Remember(text);
                if (_option.ClearAfterSend)
                    InputText = "";
            }
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    private void PreviousInput()
    {
        if (_historyIndex <= 0)
            return;
        _historyIndex--;
        InputText = _inputHistory[_historyIndex];
    }

    [RelayCommand]
    private void NextInput()
    {
        if (_historyIndex >= _inputHistory.Count)
            return;
        _historyIndex++;
        InputText = _historyIndex == _inputHistory.Count ? "" : _inputHistory[_historyIndex];
    }

    [RelayCommand]
    private void ClearLog() => LogLines.Clear();

    private void Remember(string text)
    {
        if (_inputHistory.Count == 0 || _inputHistory[^1] != text)
            _inputHistory.Add(text);
        if (_inputHistory.Count > MaximumInputHistory)
            _inputHistory.RemoveAt(0);
        _historyIndex = _inputHistory.Count;
    }
}
