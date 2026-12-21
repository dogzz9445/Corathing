using System.Collections.ObjectModel;

using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CommunityToolkit.Mvvm.Messaging;

using Corathing.Contracts.Attributes;
using Corathing.Contracts.Bases;
using Corathing.Contracts.DataContexts;
using Corathing.Contracts.Live;
using Corathing.Contracts.Messages;
using Corathing.Contracts.Services;
using Corathing.Widgets.Basics.Widgets.ActionButtons;
using Corathing.Widgets.Basics.Widgets.Lives;

using Microsoft.Extensions.DependencyInjection;

namespace Corathing.Widgets.Basics.Widgets.ItemLists;

/// <summary>
/// 목록의 한 줄.
/// </summary>
public sealed class ItemRowContext(LiveItem item)
{
    public LiveItem Item { get; } = item;

    public string Id => Item.Id;

    public string Title => Item.Title;

    public string? Subtitle => Item.Subtitle;

    public bool IsActive => Item.IsActive;
}

/// <summary>
/// 편집 칸 하나. 값은 늘 글자로 넘긴다 (참거짓은 "true"/"false").
/// </summary>
public partial class ItemFieldEditContext(LiveItemFieldInfo field) : ObservableObject
{
    public LiveItemFieldInfo Field { get; } = field;

    public string Id => Field.Id;

    public string Label => Field.Required ? $"{Field.Name} *" : Field.Name;

    public string? Description => Field.Description;

    public bool IsBoolean => Field.Kind == LiveValueKind.Boolean;

    [ObservableProperty]
    private string? _text;

    [ObservableProperty]
    private bool _isChecked;

    public string Value => IsBoolean ? (IsChecked ? "true" : "false") : Text?.Trim() ?? "";

    public void Load(string? value)
    {
        if (IsBoolean)
            IsChecked = bool.TryParse(value, out var on) && on;
        else
            Text = value;
    }
}

[EntryCoraWidget(
    contextType: typeof(ItemListWidgetContext),
    customSettingsType: typeof(ItemListOption),
    customSettingsContextType: typeof(ItemListOptionContext),
    name: "Create Item List",
    description: "Shows the items of a data source (e.g. network profiles) and runs, adds or edits them.",
    menuPath: "Default/Item List",
    menuOrder: 0,
    visibleTitle: true,
    defaultColumnSpan: 3,
    defaultRowSpan: 3,
    minimumColumnSpan: 2,
    minimumRowSpan: 2
    )]
[EntryCoraWidgetName(ApplicationLanguage.en_US, "Item List")]
[EntryCoraWidgetName(ApplicationLanguage.ko_KR, "리스트")]
[EntryCoraWidgetDescription(ApplicationLanguage.en_US, "Shows the items of a data source (e.g. network profiles) and runs, adds or edits them")]
[EntryCoraWidgetDescription(ApplicationLanguage.ko_KR, "데이터소스의 항목(예: 네트워크 프로파일)을 보여주고 적용·추가·수정")]
[EntryCoraWidgetDefaultTitle(ApplicationLanguage.en_US, "List")]
[EntryCoraWidgetDefaultTitle(ApplicationLanguage.ko_KR, "리스트")]
public partial class ItemListWidgetContext : LiveWidgetContext
{
    private ItemListOption _option = new();
    private LiveDataSourceContext? _dataSource;
    private LiveCollectionInfo? _collection;
    private string? _editingItemId;

    public ObservableCollection<ItemRowContext> Items { get; } = new();

    public ObservableCollection<ItemFieldEditContext> EditorFields { get; } = new();

    [ObservableProperty]
    private string _runText = "Apply";

    [ObservableProperty]
    private bool _canEdit;

    [ObservableProperty]
    private bool _canDuplicate;

    [ObservableProperty]
    private bool _isEditing;

    [ObservableProperty]
    private string? _editorTitle;

    [ObservableProperty]
    private string? _emptyText;

    [ObservableProperty]
    private string? _statusText;

    /// <summary>
    /// 마지막 실행 결과. 아직 실행 전이면 null.
    /// </summary>
    [ObservableProperty]
    private bool? _lastSucceeded;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(RunItemCommand), nameof(DuplicateItemCommand), nameof(RemoveItemCommand), nameof(SaveEditCommand))]
    private bool _isBusy;

    private ILiveItemSource? ItemSource => _dataSource as ILiveItemSource;

    private string ItemAction =>
        !string.IsNullOrWhiteSpace(_option.ItemAction) ? _option.ItemAction.Trim()
        : _collection?.ItemActions.FirstOrDefault() ?? LiveActions.Apply;

    public override void OnStateChanged(WidgetState state)
    {
        if (state.CustomSettings is not ItemListOption option)
            return;
        _option = option;

        var dataSource = _services?.GetRequiredService<IDataSourceService>()
            .GetDataSourceContext<LiveDataSourceContext>(option.DataSourceId);
        if (!ReferenceEquals(dataSource, _dataSource))
        {
            if (ItemSource != null)
                ItemSource.ItemsChanged -= OnItemsChanged;
            _dataSource = dataSource;
            if (ItemSource != null)
                ItemSource.ItemsChanged += OnItemsChanged;
        }

        var collections = ItemSource?.Collections ?? [];
        _collection = string.IsNullOrWhiteSpace(option.Collection)
            ? collections.FirstOrDefault()
            : collections.FirstOrDefault(c => c.Id == option.Collection.Trim());

        var actions = _dataSource?.Actions ?? [];
        RunText = actions.FirstOrDefault(a => a.Id == ItemAction)?.Name ?? ItemAction;
        CanEdit = option.AllowEdit && _collection is { Editable: true }
            && actions.Any(a => a.Id == LiveActions.Add) && actions.Any(a => a.Id == LiveActions.Update);
        CanDuplicate = option.AllowEdit && actions.Any(a => a.Id == LiveActions.Duplicate);
        IsEditing = false;
        LastSucceeded = null;
        StatusText = null;

        Reload();
        Resubscribe();
    }

    public override void OnDestroy()
    {
        base.OnDestroy();
        if (ItemSource != null)
            ItemSource.ItemsChanged -= OnItemsChanged;
    }

    // 값은 쓰지 않지만 구독해야 데이터소스가 바뀐 상태(예: 어댑터 주소 변경)를 따라간다.
    protected override IDisposable? CreateSubscription() => _dataSource?.Subscribe(null, _ => { });

    private void OnItemsChanged(object? sender, string collectionId)
    {
        if (_collection != null && collectionId == _collection.Id)
            Reload();
    }

    private void Reload()
    {
        Items.Clear();
        if (_dataSource == null)
        {
            EmptyText = "No data source selected.";
            return;
        }
        if (ItemSource == null || _collection == null)
        {
            EmptyText = ItemSource == null
                ? $"'{_dataSource.Name}' has no item lists."
                : $"No list '{_option.Collection}'.";
            return;
        }
        foreach (var item in ItemSource.GetItems(_collection.Id))
            Items.Add(new ItemRowContext(item));
        EmptyText = Items.Count > 0 ? null
            : CanEdit ? "No items yet. Add one with +."
            : "No items.";
    }

    private bool CanInvoke(ItemRowContext? row) => !IsBusy && row != null;

    [RelayCommand(CanExecute = nameof(CanInvoke))]
    private async Task RunItemAsync(ItemRowContext? row)
    {
        if (EditMode == true || row == null)
            return;
        await InvokeAsync(ItemAction, new Dictionary<string, string> { [LiveActions.ItemArgument] = row.Id });
    }

    [RelayCommand(CanExecute = nameof(CanInvoke))]
    private async Task DuplicateItemAsync(ItemRowContext? row)
    {
        if (row == null)
            return;
        await InvokeAsync(LiveActions.Duplicate, new Dictionary<string, string> { [LiveActions.ItemArgument] = row.Id });
    }

    [RelayCommand(CanExecute = nameof(CanInvoke))]
    private async Task RemoveItemAsync(ItemRowContext? row)
    {
        if (row == null)
            return;
        await InvokeAsync(LiveActions.Remove, new Dictionary<string, string> { [LiveActions.ItemArgument] = row.Id });
    }

    [RelayCommand]
    private void StartAdd()
    {
        if (_collection == null)
            return;
        OpenEditor(null, "New item", null);
    }

    [RelayCommand]
    private void StartEdit(ItemRowContext? row)
    {
        if (_collection == null || row == null)
            return;
        OpenEditor(row.Id, row.Title, row.Item.Fields);
    }

    [RelayCommand]
    private void CancelEdit()
    {
        IsEditing = false;
        _editingItemId = null;
    }

    private bool CanSave() => !IsBusy;

    [RelayCommand(CanExecute = nameof(CanSave))]
    private async Task SaveEditAsync()
    {
        if (_collection == null)
            return;
        var arguments = EditorFields.ToDictionary(f => f.Id, f => f.Value, StringComparer.Ordinal);
        LiveActionResult result;
        if (_editingItemId == null)
        {
            arguments[LiveActions.CollectionArgument] = _collection.Id;
            result = await InvokeAsync(LiveActions.Add, arguments);
        }
        else
        {
            arguments[LiveActions.ItemArgument] = _editingItemId;
            result = await InvokeAsync(LiveActions.Update, arguments);
        }
        if (result.Success)
            CancelEdit();
    }

    /// <summary>
    /// 이 항목을 실행하는 액션 버튼 위젯을 같은 워크플로에 만든다.
    /// </summary>
    [RelayCommand]
    private void MakeButton(ItemRowContext? row)
    {
        if (row == null || _option.DataSourceId == null)
            return;
        WeakReferenceMessenger.Default.Send(new CreateWidgetRequestMessage(
            typeof(ActionButtonWidgetContext).FullName!,
            new ActionButtonOption
            {
                DataSourceId = _option.DataSourceId,
                Action = ItemAction,
                Label = row.Title,
                Arguments = new Dictionary<string, string> { [LiveActions.ItemArgument] = row.Id },
            },
            row.Title,
            WidgetId));
        LastSucceeded = true;
        StatusText = $"Added a button for {row.Title}.";
    }

    private void OpenEditor(string? itemId, string title, IReadOnlyDictionary<string, string>? values)
    {
        EditorFields.Clear();
        foreach (var field in _collection!.Fields)
        {
            var edit = new ItemFieldEditContext(field);
            edit.Load(values != null && values.TryGetValue(field.Id, out var value) ? value : null);
            EditorFields.Add(edit);
        }
        _editingItemId = itemId;
        EditorTitle = title;
        IsEditing = true;
    }

    private async Task<LiveActionResult> InvokeAsync(string actionId, Dictionary<string, string> arguments)
    {
        if (_dataSource == null)
            return LiveActionResult.Fail("No data source selected.");
        IsBusy = true;
        StatusText = null;
        try
        {
            var result = await _dataSource.InvokeAsync(actionId, arguments);
            LastSucceeded = result.Success;
            StatusText = result.Message ?? (result.Success ? "Done" : "Failed");
            return result;
        }
        finally
        {
            IsBusy = false;
        }
    }
}
