using System.Collections.ObjectModel;
using System.ComponentModel;

using CommunityToolkit.Mvvm.ComponentModel;

using Corathing.Contracts.DataContexts;
using Corathing.Contracts.Live;
using Corathing.Widgets.Basics.DataSources.Lives;

namespace Corathing.Widgets.Basics.Widgets.ItemLists;

public partial class ItemListOptionContext : CustomSettingsContext
{
    [ObservableProperty]
    private LiveDataSourceSelector? _dataSourceSelector;

    public ObservableCollection<LiveCollectionInfo> Collections { get; } = new();

    public ObservableCollection<LiveActionInfo> Actions { get; } = new();

    [ObservableProperty]
    private string? _collection;

    [ObservableProperty]
    private string? _itemAction;

    [ObservableProperty]
    private bool _allowEdit = true;

    [ObservableProperty]
    private string? _hint;

    protected override void OnCreate(object? defaultOption)
    {
        if (defaultOption is not ItemListOption option)
            throw new ArgumentException($"Not a valid type for CustomSettings {nameof(ItemListOption)}");

        DataSourceSelector = new LiveDataSourceSelector(Services!);
        DataSourceSelector.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(DataSourceSelector.SelectedDataSourceContext))
                LoadChoices();
            OnPropertyChanged(new PropertyChangedEventArgs(nameof(DataSourceSelector)));
        };
        CustomSettings = option;
    }

    protected override void OnContextChanged()
    {
        if (CustomSettings is not ItemListOption option)
            throw new ArgumentException($"Not a valid type for CustomSettings {nameof(ItemListOption)}");

        option.DataSourceId = DataSourceSelector?.SelectedDataSourceContext?.DataSourceId;
        option.Collection = string.IsNullOrWhiteSpace(Collection) ? null : Collection.Trim();
        option.ItemAction = string.IsNullOrWhiteSpace(ItemAction) ? null : ItemAction.Trim();
        option.AllowEdit = AllowEdit;
        CustomSettings = option;
    }

    protected override void OnSettingsChanged(object? option)
    {
        if (option is not ItemListOption listOption)
            throw new ArgumentException($"Not a valid type for CustomSettings {nameof(ItemListOption)}");

        DataSourceSelector?.Select(listOption.DataSourceId);
        Collection = listOption.Collection;
        ItemAction = listOption.ItemAction;
        AllowEdit = listOption.AllowEdit;
    }

    private void LoadChoices()
    {
        Collections.Clear();
        Actions.Clear();
        var dataSource = DataSourceSelector?.SelectedDataSourceContext;
        if (dataSource is ILiveItemSource items)
        {
            foreach (var collection in items.Collections)
                Collections.Add(collection);
            Hint = null;
        }
        else
        {
            Hint = dataSource == null ? null : $"'{dataSource.Name}' has no item lists. Pick a source such as Network Profiles.";
        }
        foreach (var action in dataSource?.Actions ?? [])
            Actions.Add(action);
    }
}
