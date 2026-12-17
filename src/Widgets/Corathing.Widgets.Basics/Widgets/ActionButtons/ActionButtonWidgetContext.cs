using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

using Corathing.Contracts.Attributes;
using Corathing.Contracts.Bases;
using Corathing.Contracts.DataContexts;
using Corathing.Contracts.Live;
using Corathing.Contracts.Services;

using Microsoft.Extensions.DependencyInjection;

namespace Corathing.Widgets.Basics.Widgets.ActionButtons;

[EntryCoraWidget(
    contextType: typeof(ActionButtonWidgetContext),
    customSettingsType: typeof(ActionButtonOption),
    customSettingsContextType: typeof(ActionButtonOptionContext),
    name: "Create Action Button",
    description: "Runs an action of a live data source when clicked.",
    menuPath: "Default/Action Button",
    menuOrder: 0,
    visibleTitle: false,
    defaultColumnSpan: 2,
    defaultRowSpan: 1,
    minimumColumnSpan: 1,
    minimumRowSpan: 1
    )]
[EntryCoraWidgetName(ApplicationLanguage.en_US, "Action Button")]
[EntryCoraWidgetName(ApplicationLanguage.ko_KR, "액션 버튼")]
[EntryCoraWidgetDescription(ApplicationLanguage.en_US, "Runs an action of a live data source when clicked")]
[EntryCoraWidgetDescription(ApplicationLanguage.ko_KR, "누르면 실시간 데이터소스의 액션을 실행")]
[EntryCoraWidgetDefaultTitle(ApplicationLanguage.en_US, "Action")]
[EntryCoraWidgetDefaultTitle(ApplicationLanguage.ko_KR, "액션")]
public partial class ActionButtonWidgetContext : WidgetContext
{
    private ActionButtonOption _option = new();
    private LiveDataSourceContext? _dataSource;

    [ObservableProperty]
    private string _labelText = "";

    [ObservableProperty]
    private string? _statusText;

    /// <summary>
    /// 마지막 실행 결과. 아직 실행 전이면 null.
    /// </summary>
    [ObservableProperty]
    private bool? _lastSucceeded;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(InvokeCommand))]
    private bool _isBusy;

    public override void OnStateChanged(WidgetState state)
    {
        if (state.CustomSettings is not ActionButtonOption option)
            return;
        _option = option;
        _dataSource = _services?.GetRequiredService<IDataSourceService>()
            .GetDataSourceContext<LiveDataSourceContext>(option.DataSourceId);

        var action = ResolveAction();
        LabelText = !string.IsNullOrWhiteSpace(option.Label) ? option.Label
            : action?.Name ?? option.Action ?? "Action";
        StatusText = _dataSource == null ? "No data source selected."
            : action == null ? $"No action '{option.Action}'."
            : null;
        LastSucceeded = null;
        InvokeCommand.NotifyCanExecuteChanged();
    }

    private LiveActionInfo? ResolveAction()
    {
        if (_dataSource == null)
            return null;
        return string.IsNullOrWhiteSpace(_option.Action)
            ? _dataSource.Actions.FirstOrDefault()
            : _dataSource.Actions.FirstOrDefault(a => a.Id == _option.Action.Trim());
    }

    private bool CanInvoke() => !IsBusy && ResolveAction() != null;

    [RelayCommand(CanExecute = nameof(CanInvoke))]
    private async Task InvokeAsync()
    {
        if (EditMode == true || _dataSource == null || ResolveAction() is not { } action)
            return;

        IsBusy = true;
        StatusText = null;
        try
        {
            var result = await _dataSource.InvokeAsync(action.Id, _option.Arguments);
            LastSucceeded = result.Success;
            StatusText = result.Message ?? (result.Success ? "Done" : "Failed");
        }
        finally
        {
            IsBusy = false;
        }
    }
}
