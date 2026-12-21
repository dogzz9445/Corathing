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

    /// <summary>
    /// 데이터소스가 항목 목록(<see cref="ILiveItemSource"/>)을 내면 그 항목들.
    /// </summary>
    public ObservableCollection<LiveItem> Items { get; } = new();

    /// <summary>
    /// 액션 인자 <c>item</c>. 비우면 넣지 않는다.
    /// </summary>
    [ObservableProperty]
    private string? _item;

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
        option.Arguments = WithItem(ParseArguments(ArgumentsText), Item);
        CustomSettings = option;
    }

    protected override void OnSettingsChanged(object? option)
    {
        if (option is not ActionButtonOption actionButtonOption)
            throw new ArgumentException($"Not a valid type for CustomSettings {nameof(ActionButtonOption)}");

        DataSourceSelector?.Select(actionButtonOption.DataSourceId);
        Action = actionButtonOption.Action;
        Label = actionButtonOption.Label;
        Item = actionButtonOption.Arguments?.GetValueOrDefault(LiveActions.ItemArgument);
        var others = actionButtonOption.Arguments?.Where(p => p.Key != LiveActions.ItemArgument).ToList();
        ArgumentsText = others == null || others.Count == 0
            ? null
            : string.Join(Environment.NewLine, others.Select(p => $"{p.Key}={p.Value}"));
    }

    private void LoadActions()
    {
        Actions.Clear();
        foreach (var action in DataSourceSelector?.SelectedDataSourceContext?.Actions ?? [])
            Actions.Add(action);

        Items.Clear();
        if (DataSourceSelector?.SelectedDataSourceContext is ILiveItemSource source)
        {
            foreach (var collection in source.Collections)
                foreach (var item in source.GetItems(collection.Id))
                    Items.Add(item);
        }
    }

    internal static Dictionary<string, string>? WithItem(Dictionary<string, string>? arguments, string? item)
    {
        if (string.IsNullOrWhiteSpace(item))
            return arguments;
        arguments ??= new Dictionary<string, string>(StringComparer.Ordinal);
        arguments[LiveActions.ItemArgument] = item.Trim();
        return arguments;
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
