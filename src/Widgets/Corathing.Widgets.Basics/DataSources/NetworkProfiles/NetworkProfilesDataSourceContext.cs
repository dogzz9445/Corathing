using System.Diagnostics;
using System.Net.NetworkInformation;

using CommunityToolkit.Mvvm.Input;
using CommunityToolkit.Mvvm.Messaging;

using Corathing.Contracts.Attributes;
using Corathing.Contracts.Bases;
using Corathing.Contracts.DataContexts;
using Corathing.Contracts.Live;
using Corathing.Contracts.Messages;
using Corathing.Contracts.Services;
using Corathing.Widgets.Basics.Widgets.ItemLists;

using C = Corathing.Widgets.Basics.DataSources.NetworkProfiles.NetworkProfileCommands;

namespace Corathing.Widgets.Basics.DataSources.NetworkProfiles;

/// <summary>
/// 네트워크 어댑터 IPv4 설정을 프로파일로 저장해 두고 골라서 적용한다 (IPMate 를 본뜸). 적용은 netsh 를 관리자 권한으로 실행한다.
/// <para>
/// 항목 목록(<see cref="ILiveItemSource"/>): <c>profiles</c> — 필드 name, adapter, dhcp, address, mask, gateway, dnsDhcp, dns1, dns2.
/// 포인트: <c>active</c>(지금 설정과 같은 프로파일 이름), <c>address</c>(기본 어댑터의 IP), <c>adapter</c>(기본 어댑터 이름).
/// 액션: <c>apply</c>(item), <c>add</c>(필드), <c>update</c>(item + 필드), <c>remove</c>(item), <c>duplicate</c>(item),
/// <c>capture</c>(adapter: 비우면 기본 어댑터 — 지금 설정을 새 프로파일로), <c>refresh</c>.
/// </para>
/// </summary>
[EntryCoraDataSource(
    dataSourceType: typeof(NetworkProfilesDataSourceContext),
    optionType: typeof(NetworkProfilesDataSourceOption),
    settingsContextType: typeof(NetworkProfilesDataSourceOptionContext),
    name: "Network Profiles",
    description: "Saved IP settings for network adapters, applied with one click (like IPMate).",
    defaultTitle: "Network Profiles"
)]
[EntryCoraDataSourceDefaultTitle(ApplicationLanguage.en_US, "Network Profiles")]
[EntryCoraDataSourceDefaultTitle(ApplicationLanguage.ko_KR, "네트워크 프로파일")]
[EntryCoraDataSourceName(ApplicationLanguage.en_US, "Network Profiles")]
[EntryCoraDataSourceName(ApplicationLanguage.ko_KR, "네트워크 프로파일")]
[EntryCoraDataSourceDescription(ApplicationLanguage.en_US, "Saved IP settings for network adapters, applied with one click (like IPMate).")]
[EntryCoraDataSourceDescription(ApplicationLanguage.ko_KR, "어댑터 IP 설정을 저장해 두고 골라서 적용 (IPMate 처럼).")]
public partial class NetworkProfilesDataSourceContext : LiveDataSourceContext, ILiveItemSource
{
    public const string CollectionId = "profiles";
    public const string CaptureAction = "capture";
    public const string AdapterArgument = "adapter";

    public const string ActivePoint = "active";
    public const string AddressPoint = "address";
    public const string AdapterPoint = "adapter";

    private static readonly LiveItemFieldInfo[] Fields =
    [
        new(C.NameField, "Name", Required: true),
        new(C.AdapterField, "Adapter", Description: "Empty: the default adapter."),
        new(C.DhcpField, "Automatic IP (DHCP)", LiveValueKind.Boolean),
        new(C.AddressField, "IP address", Description: "e.g. 192.168.0.10"),
        new(C.MaskField, "Subnet mask", Description: "e.g. 255.255.255.0"),
        new(C.GatewayField, "Gateway"),
        new(C.DnsDhcpField, "Automatic DNS", LiveValueKind.Boolean, Description: "Only with automatic IP."),
        new(C.PrimaryDnsField, "Primary DNS"),
        new(C.SecondaryDnsField, "Secondary DNS"),
    ];

    private static readonly LiveCollectionInfo[] SupportedCollections =
    [
        new(CollectionId, "Profiles", Fields, [LiveActions.Apply, LiveActions.Duplicate], Editable: true),
    ];

    private static readonly LiveActionInfo[] SupportedActions =
    [
        new(LiveActions.Apply, "Apply", "Apply a profile to its adapter (asks for administrator rights).",
            [new LiveActionParameter(LiveActions.ItemArgument, "Profile id.", Required: true)]),
        new(LiveActions.Add, "Add", "Add a profile. Arguments: field ids (name, adapter, dhcp, address, mask, gateway, dnsDhcp, dns1, dns2).",
            [
                new LiveActionParameter(LiveActions.CollectionArgument, "profiles"),
                new LiveActionParameter(C.NameField, "Profile name.", Required: true),
            ]),
        new(LiveActions.Update, "Update", "Change fields of a profile. Fields not given stay as they are.",
            [new LiveActionParameter(LiveActions.ItemArgument, "Profile id.", Required: true)]),
        new(LiveActions.Remove, "Remove", "Remove a profile.",
            [new LiveActionParameter(LiveActions.ItemArgument, "Profile id.", Required: true)]),
        new(LiveActions.Duplicate, "Duplicate", "Copy a profile.",
            [new LiveActionParameter(LiveActions.ItemArgument, "Profile id.", Required: true)]),
        new(CaptureAction, "Capture current", "Save an adapter's current settings as a new profile.",
            [new LiveActionParameter(AdapterArgument, "Adapter name. Empty: the default adapter.")]),
        new(LiveActions.Refresh, "Refresh", "Read the adapters again."),
    ];

    private static readonly LivePointInfo[] SupportedPoints =
    [
        new(ActivePoint, "Active profile", LiveValueKind.Text, Description: "Names of the profiles that match the current settings."),
        new(AddressPoint, "IP address", LiveValueKind.Text, Description: "IPv4 address of the default adapter."),
        new(AdapterPoint, "Adapter", LiveValueKind.Text, Description: "The default adapter."),
    ];

    private NetworkProfilesDataSourceOption _option = new();
    private IReadOnlyList<NetworkAdapterConfig> _adapters = [];
    private HashSet<string> _activeIds = new(StringComparer.Ordinal);
    private SynchronizationContext? _liveContext;

    /// <summary>
    /// 어댑터를 읽고 바꾸는 쪽. 테스트에서 바꿔 끼운다.
    /// </summary>
    public INetworkConfigurator Configurator { get; set; } = new WindowsNetworkConfigurator();

    /// <summary>
    /// 적용을 확인할 때 어댑터를 다시 읽는 횟수와 간격 (DHCP 는 바로 반영되지 않는다).
    /// </summary>
    public int VerifyAttempts { get; set; } = 3;

    public TimeSpan VerifyDelay { get; set; } = TimeSpan.FromSeconds(1);

    public event EventHandler<string>? ItemsChanged;

    public IReadOnlyList<LiveCollectionInfo> Collections => SupportedCollections;

    public override IReadOnlyList<LiveActionInfo> Actions => SupportedActions;

    public IReadOnlyList<NetworkProfile> Profiles => _option.Profiles;

    public IReadOnlyList<NetworkAdapterConfig> Adapters => _adapters;

    public IReadOnlyList<LiveItem> GetItems(string collectionId)
    {
        if (collectionId != CollectionId)
            return [];
        return _option.Profiles
            .Select(p => new LiveItem(p.Id, p.Name, C.Describe(p), C.ToFields(p), _activeIds.Contains(p.Id)))
            .ToList();
    }

    public override void OnStateChanged(DataSourceState state)
    {
        if (state.CustomSettigns is not NetworkProfilesDataSourceOption option)
        {
            option = new NetworkProfilesDataSourceOption();
            state.CustomSettigns = option;
        }
        _option = option;
        _option.Profiles ??= new List<NetworkProfile>();
        Hub.SetPoints(SupportedPoints);
        ReadAdapters(forceItemsChanged: true);
    }

    protected override void OnStartLive()
    {
        _liveContext = SynchronizationContext.Current;
        NetworkChange.NetworkAddressChanged += OnNetworkAddressChanged;
        ReadAdapters();
    }

    protected override void OnStopLive()
    {
        NetworkChange.NetworkAddressChanged -= OnNetworkAddressChanged;
        _liveContext = null;
    }

    public override void OnDestroy()
    {
        NetworkChange.NetworkAddressChanged -= OnNetworkAddressChanged;
        base.OnDestroy();
    }

    private void OnNetworkAddressChanged(object? sender, EventArgs e)
    {
        // 다른 스레드에서 온다. 목록 변경 알림은 위젯(UI 스레드)이 받으므로 구독한 스레드로 넘긴다.
        if (_liveContext != null)
            _liveContext.Post(_ => ReadAdapters(), null);
        else
            ReadAdapters();
    }

    protected override async Task<LiveActionResult> OnInvokeAsync(
        LiveActionInfo action, IReadOnlyDictionary<string, string> arguments, CancellationToken cancellationToken)
    {
        switch (action.Id)
        {
            case LiveActions.Refresh:
                ReadAdapters();
                return LiveActionResult.Ok();

            case LiveActions.Apply:
                return await ApplyAsync(arguments[LiveActions.ItemArgument].Trim(), cancellationToken);

            case LiveActions.Add:
            {
                if (arguments.TryGetValue(LiveActions.CollectionArgument, out var collection)
                    && !string.IsNullOrWhiteSpace(collection) && collection.Trim() != CollectionId)
                    return LiveActionResult.Fail($"no collection '{collection}'. Collections: {CollectionId}");
                var profile = new NetworkProfile { Id = C.NextId(_option.Profiles.Select(p => p.Id)) };
                if (C.ApplyFields(profile, arguments) is { } fieldError)
                    return LiveActionResult.Fail(fieldError);
                return AddProfile(profile);
            }

            case LiveActions.Update:
            {
                if (!TryFind(arguments, out var index, out var error))
                    return LiveActionResult.Fail(error!);
                var profile = _option.Profiles[index].Clone();
                if (C.ApplyFields(profile, arguments) is { } fieldError)
                    return LiveActionResult.Fail(fieldError);
                if (C.Validate(profile) is { } invalid)
                    return LiveActionResult.Fail(invalid);
                _option.Profiles[index] = profile;
                Changed();
                return LiveActionResult.Ok($"updated {profile.Name}");
            }

            case LiveActions.Remove:
            {
                if (!TryFind(arguments, out var index, out var error))
                    return LiveActionResult.Fail(error!);
                var removed = _option.Profiles[index];
                _option.Profiles.RemoveAt(index);
                Changed();
                return LiveActionResult.Ok($"removed {removed.Name}");
            }

            case LiveActions.Duplicate:
            {
                if (!TryFind(arguments, out var index, out var error))
                    return LiveActionResult.Fail(error!);
                var copy = _option.Profiles[index].Clone();
                copy.Id = C.NextId(_option.Profiles.Select(p => p.Id));
                copy.Name = $"{copy.Name} (copy)";
                _option.Profiles.Insert(index + 1, copy);
                Changed();
                return LiveActionResult.Ok($"added {copy.Name}");
            }

            case CaptureAction:
            {
                ReadAdapters();
                arguments.TryGetValue(AdapterArgument, out var requested);
                var adapterName = C.PickAdapter(_adapters, string.IsNullOrWhiteSpace(requested) ? _option.DefaultAdapter : requested);
                var adapter = C.FindAdapter(_adapters, adapterName);
                if (adapter == null)
                    return LiveActionResult.Fail(adapterName == null ? "no network adapter found." : $"no adapter '{adapterName}'.");
                if (!adapter.DhcpEnabled && adapter.Addresses.Count == 0)
                    return LiveActionResult.Fail($"'{adapter.Name}' has no IPv4 address to save.");
                var profile = C.FromConfig(adapter, C.NextId(_option.Profiles.Select(p => p.Id)), adapter.Name);
                return AddProfile(profile);
            }
        }
        return LiveActionResult.Fail($"action '{action.Id}' is not implemented.");
    }

    private LiveActionResult AddProfile(NetworkProfile profile)
    {
        if (string.IsNullOrWhiteSpace(profile.Name))
            profile.Name = profile.Id;
        if (C.Validate(profile) is { } invalid)
            return LiveActionResult.Fail(invalid);
        _option.Profiles.Add(profile);
        Changed();
        return LiveActionResult.Ok($"added {profile.Name} ({profile.Id})");
    }

    private async Task<LiveActionResult> ApplyAsync(string id, CancellationToken cancellationToken)
    {
        var profile = _option.Profiles.FirstOrDefault(p => p.Id == id);
        if (profile == null)
            return LiveActionResult.Fail(NoProfile(id));
        if (C.Validate(profile) is { } invalid)
            return LiveActionResult.Fail($"{profile.Name}: {invalid}");

        if (_adapters.Count == 0)
            ReadAdapters();
        var adapter = C.PickAdapter(_adapters, profile.Adapter ?? _option.DefaultAdapter);
        if (adapter == null)
            return LiveActionResult.Fail("no network adapter found.");
        if (!C.IsSafeAdapterName(adapter))
            return LiveActionResult.Fail($"adapter name '{adapter}' has characters that cannot be used.");

        var result = await Configurator.ApplyAsync(C.BuildCommands(profile, adapter), cancellationToken);
        if (!result.Success)
        {
            ReadAdapters();
            return result;
        }

        for (var attempt = 0; attempt < Math.Max(1, VerifyAttempts); attempt++)
        {
            if (attempt > 0)
                await Task.Delay(VerifyDelay, cancellationToken);
            ReadAdapters();
            if (C.FindAdapter(_adapters, adapter) is { } config && C.Matches(profile, config))
                return LiveActionResult.Ok($"{profile.Name} applied to {adapter}");
        }
        return LiveActionResult.Ok($"{profile.Name} sent to {adapter}; the adapter has not shown the new settings yet.");
    }

    private bool TryFind(IReadOnlyDictionary<string, string> arguments, out int index, out string? error)
    {
        var id = arguments[LiveActions.ItemArgument].Trim();
        index = _option.Profiles.FindIndex(p => p.Id == id);
        error = index < 0 ? NoProfile(id) : null;
        return index >= 0;
    }

    private string NoProfile(string id)
        => _option.Profiles.Count == 0
            ? $"no profile '{id}'; there are no profiles yet."
            : $"no profile '{id}'. Profiles: {string.Join(", ", _option.Profiles.Select(p => p.Id))}";

    private void Changed()
    {
        // 옵션 객체는 상태의 것과 같으므로 저장하면 파일에 남는다.
        SaveState();
        ReadAdapters(forceItemsChanged: true);
    }

    private void ReadAdapters(bool forceItemsChanged = false)
    {
        try
        {
            _adapters = Configurator.ReadAdapters();
        }
        catch (Exception exception)
        {
            Debug.WriteLine($"[NetworkProfiles] {Name}: reading adapters failed: {exception.Message}");
            _adapters = [];
        }

        var active = new HashSet<string>(StringComparer.Ordinal);
        foreach (var profile in _option.Profiles)
        {
            var adapterName = C.PickAdapter(_adapters, profile.Adapter ?? _option.DefaultAdapter);
            if (C.FindAdapter(_adapters, adapterName) is { } config && C.Matches(profile, config))
                active.Add(profile.Id);
        }

        var changed = forceItemsChanged || !active.SetEquals(_activeIds);
        _activeIds = active;

        var now = DateTimeOffset.Now;
        var defaultAdapter = C.FindAdapter(_adapters, C.PickAdapter(_adapters, _option.DefaultAdapter));
        Hub.Publish(new List<LivePointUpdate>
        {
            new(ActivePoint, LiveValue.FromText(string.Join(", ", _option.Profiles.Where(p => active.Contains(p.Id)).Select(p => p.Name)), now)),
            new(AddressPoint, LiveValue.FromText(defaultAdapter?.Addresses.FirstOrDefault()?.Address ?? "", now)),
            new(AdapterPoint, LiveValue.FromText(defaultAdapter?.Name ?? "", now)),
        });

        if (changed)
            ItemsChanged?.Invoke(this, CollectionId);
    }

    /// <summary>
    /// 이 데이터소스를 보여주는 리스트 위젯을 지금 워크플로에 만든다 (데이터소스 관리 화면의 버튼).
    /// </summary>
    [RelayCommand]
    private void CreateListWidget()
    {
        if (DataSourceId == null)
            return;
        WeakReferenceMessenger.Default.Send(new CreateWidgetRequestMessage(
            ItemListOption.WidgetContextTypeName,
            new ItemListOption { DataSourceId = DataSourceId, Collection = CollectionId },
            Name));
    }
}
