using System.Collections.ObjectModel;
using System.ComponentModel;

using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

using Corathing.Contracts.DataContexts;

using C = Corathing.Widgets.Basics.DataSources.NetworkProfiles.NetworkProfileCommands;

namespace Corathing.Widgets.Basics.DataSources.NetworkProfiles;

/// <summary>
/// 설정 화면의 프로파일 한 줄.
/// </summary>
public partial class NetworkProfileRowContext : ObservableObject
{
    public string Id { get; set; } = "";

    [ObservableProperty]
    private string _name = "";

    [ObservableProperty]
    private string? _adapter;

    [ObservableProperty]
    private bool _useDhcp;

    [ObservableProperty]
    private string? _address;

    [ObservableProperty]
    private string? _subnetMask;

    [ObservableProperty]
    private string? _gateway;

    [ObservableProperty]
    private bool _useDhcpDns;

    [ObservableProperty]
    private string? _primaryDns;

    [ObservableProperty]
    private string? _secondaryDns;

    /// <summary>
    /// 저장할 수 없는 이유. 비어 있으면 문제없음.
    /// </summary>
    [ObservableProperty]
    private string? _error;

    public static NetworkProfileRowContext From(NetworkProfile profile) => new()
    {
        Id = profile.Id,
        Name = profile.Name,
        Adapter = profile.Adapter,
        UseDhcp = profile.UseDhcp,
        Address = profile.Address,
        SubnetMask = profile.SubnetMask,
        Gateway = profile.Gateway,
        UseDhcpDns = profile.UseDhcpDns,
        PrimaryDns = profile.PrimaryDns,
        SecondaryDns = profile.SecondaryDns,
    };

    public NetworkProfile ToProfile() => new()
    {
        Id = Id,
        Name = Name.Trim(),
        Adapter = Blank(Adapter),
        UseDhcp = UseDhcp,
        Address = Blank(Address),
        SubnetMask = Blank(SubnetMask),
        Gateway = Blank(Gateway),
        UseDhcpDns = UseDhcpDns,
        PrimaryDns = Blank(PrimaryDns),
        SecondaryDns = Blank(SecondaryDns),
    };

    private static string? Blank(string? text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();
}

/// <summary>
/// 데이터소스 설정: 기본 어댑터와 프로파일 목록 (추가·수정·삭제, 지금 설정 가져오기).
/// </summary>
public partial class NetworkProfilesDataSourceOptionContext : CustomSettingsContext
{
    private readonly INetworkConfigurator _configurator = new WindowsNetworkConfigurator();

    public ObservableCollection<NetworkProfileRowContext> Rows { get; } = new();

    /// <summary>
    /// 고를 수 있는 어댑터 이름.
    /// </summary>
    public ObservableCollection<string> AdapterNames { get; } = new();

    [ObservableProperty]
    private string? _defaultAdapter;

    [ObservableProperty]
    private string? _status;

    protected override void OnCreate(object? defaultOption)
    {
        if (defaultOption is not NetworkProfilesDataSourceOption)
            throw new ArgumentException($"Not a valid type for CustomSettings {nameof(NetworkProfilesDataSourceOption)}");
        LoadAdapterNames();
    }

    [RelayCommand]
    private void AddProfile()
    {
        AddRow(new NetworkProfileRowContext
        {
            Id = C.NextId(Rows.Select(r => r.Id)),
            Name = $"Profile {Rows.Count + 1}",
            UseDhcp = true,
            UseDhcpDns = true,
        });
        RowsChanged();
    }

    /// <summary>
    /// 기본 어댑터(없으면 첫 켜진 어댑터)의 지금 설정을 새 줄로 (IPMate 의 자동 등록).
    /// </summary>
    [RelayCommand]
    private void CaptureCurrent()
    {
        IReadOnlyList<NetworkAdapterConfig> adapters;
        try
        {
            adapters = _configurator.ReadAdapters();
        }
        catch (Exception exception)
        {
            Status = exception.Message;
            return;
        }
        var adapter = C.FindAdapter(adapters, C.PickAdapter(adapters, DefaultAdapter));
        if (adapter == null)
        {
            Status = "No network adapter found.";
            return;
        }
        var profile = C.FromConfig(adapter, C.NextId(Rows.Select(r => r.Id)), adapter.Name);
        AddRow(NetworkProfileRowContext.From(profile));
        Status = $"Added the current settings of {adapter.Name}.";
        RowsChanged();
    }

    [RelayCommand]
    private void RemoveProfile(NetworkProfileRowContext row)
    {
        row.PropertyChanged -= OnRowChanged;
        Rows.Remove(row);
        RowsChanged();
    }

    protected override void OnContextChanged()
    {
        if (CustomSettings is not NetworkProfilesDataSourceOption option)
            return;

        var profiles = new List<NetworkProfile>();
        foreach (var row in Rows)
        {
            var profile = row.ToProfile();
            row.Error = C.Validate(profile);
            profiles.Add(profile);
        }
        option.DefaultAdapter = string.IsNullOrWhiteSpace(DefaultAdapter) ? null : DefaultAdapter.Trim();
        option.Profiles = profiles;
    }

    protected override void OnSettingsChanged(object? option)
    {
        if (option is not NetworkProfilesDataSourceOption networkOption)
            return;

        DefaultAdapter = networkOption.DefaultAdapter;
        foreach (var row in Rows)
            row.PropertyChanged -= OnRowChanged;
        Rows.Clear();
        foreach (var profile in networkOption.Profiles ?? [])
            AddRow(NetworkProfileRowContext.From(profile));
    }

    private void LoadAdapterNames()
    {
        AdapterNames.Clear();
        try
        {
            foreach (var adapter in _configurator.ReadAdapters())
                AdapterNames.Add(adapter.Name);
        }
        catch (Exception exception)
        {
            Status = exception.Message;
        }
    }

    private void AddRow(NetworkProfileRowContext row)
    {
        row.PropertyChanged += OnRowChanged;
        Rows.Add(row);
    }

    private void OnRowChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(NetworkProfileRowContext.Error))
            RowsChanged();
    }

    // 줄이 바뀐 것을 기반 클래스의 PropertyChanged 로 알려야 저장(OnContextChanged)이 돈다.
    private void RowsChanged() => OnPropertyChanged(new PropertyChangedEventArgs(nameof(Rows)));
}
