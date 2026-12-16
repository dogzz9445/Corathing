using System.Collections.ObjectModel;
using System.ComponentModel;

using CommunityToolkit.Mvvm.ComponentModel;

using Corathing.Contracts.DataContexts;
using Corathing.Contracts.Live;
using Corathing.Widgets.Basics.DataSources.Lives;

namespace Corathing.Widgets.Basics.Widgets.ActionButtons;

public partial class ActionButtonOptionContext : CustomSettingsContext
{
    [ObservableProperty]
    private LiveDataSourceSelector? _dataSourceSelector;

    public ObservableCollection<LiveActionInfo> Actions { get; } = new();

    [ObservableProperty]
    private string? _action;

    [ObservableProperty]
    private string? _label;

    /// <summary>
    /// 한 줄에 하나씩 <c>name=value</c>.
    /// </summary>
    [ObservableProperty]
    private string? _argumentsText;

    protected override void OnCreate(object? defaultOption)
    {
        if (defaultOption is not ActionButtonOption option)
            throw new ArgumentException($"Not a valid type for CustomSettings {nameof(ActionButtonOption)}");

        DataSourceSelector = new LiveDataSourceSelector(Services!);
        DataSourceSelector.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(DataSourceSelector.SelectedDataSourceContext))
                LoadActions();
            OnPropertyChanged(new PropertyChangedEventArgs(nameof(DataSourceSelector)));
        };
        CustomSettings = option;
    }

    protected override void OnContextChanged()
    {
        if (CustomSettings is not ActionButtonOption option)
            throw new ArgumentException($"Not a valid type for CustomSettings {nameof(ActionButtonOption)}");

        option.DataSourceId = DataSourceSelector?.SelectedDataSourceContext?.DataSourceId;
        option.Action = string.IsNullOrWhiteSpace(Action) ? null : Action.Trim();
        option.Label = string.IsNullOrWhiteSpace(Label) ? null : Label.Trim();
        option.Arguments = ParseArguments(ArgumentsText);
        CustomSettings = option;
    }

    protected override void OnSettingsChanged(object? option)
    {
        if (option is not ActionButtonOption actionButtonOption)
            throw new ArgumentException($"Not a valid type for CustomSettings {nameof(ActionButtonOption)}");

        DataSourceSelector?.Select(actionButtonOption.DataSourceId);
        Action = actionButtonOption.Action;
        Label = actionButtonOption.Label;
        ArgumentsText = actionButtonOption.Arguments == null
            ? null
            : string.Join(Environment.NewLine, actionButtonOption.Arguments.Select(p => $"{p.Key}={p.Value}"));
    }

    private void LoadActions()
    {
        Actions.Clear();
        foreach (var action in DataSourceSelector?.SelectedDataSourceContext?.Actions ?? [])
            Actions.Add(action);
    }

    internal static Dictionary<string, string>? ParseArguments(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
            return null;
        var result = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var line in text.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var separator = line.IndexOf('=');
            if (separator <= 0)
                continue;
            result[line[..separator].Trim()] = line[(separator + 1)..].Trim();
        }
        return result.Count == 0 ? null : result;
    }
}
