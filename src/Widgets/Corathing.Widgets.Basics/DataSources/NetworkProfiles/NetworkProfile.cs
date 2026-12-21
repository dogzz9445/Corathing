namespace Corathing.Widgets.Basics.DataSources.NetworkProfiles;

/// <summary>
/// 네트워크 어댑터에 적용할 IPv4 설정 묶음 하나 (IPMate 의 "프로파일").
/// </summary>
public class NetworkProfile
{
    /// <summary>
    /// 데이터소스 안에서 고유한 id. 액션 인자 <c>item</c> 과 매니페스트에 쓴다 (예: "office").
    /// </summary>
    public string Id { get; set; } = "";

    public string Name { get; set; } = "";

    /// <summary>
    /// 적용할 어댑터 이름 (예: "이더넷", "Wi-Fi"). 비우면 데이터소스의 기본 어댑터.
    /// </summary>
    public string? Adapter { get; set; }

    /// <summary>
    /// IP 를 DHCP 로 자동으로 받는다. true 면 주소·마스크·게이트웨이는 쓰지 않는다.
    /// </summary>
    public bool UseDhcp { get; set; }

    public string? Address { get; set; }

    public string? SubnetMask { get; set; }

    /// <summary>
    /// 기본 게이트웨이. 비우면 없음.
    /// </summary>
    public string? Gateway { get; set; }

    /// <summary>
    /// DNS 도 DHCP 로 받는다. 고정 IP 에서는 쓸 수 없다.
    /// </summary>
    public bool UseDhcpDns { get; set; }

    public string? PrimaryDns { get; set; }

    public string? SecondaryDns { get; set; }

    public NetworkProfile Clone() => (NetworkProfile)MemberwiseClone();
}

public sealed record NetworkAdapterAddress(string Address, string SubnetMask);

/// <summary>
/// 어댑터의 지금 IPv4 설정.
/// </summary>
public sealed record NetworkAdapterConfig(
    string Name,
    string? Description,
    bool IsUp,
    bool DhcpEnabled,
    IReadOnlyList<NetworkAdapterAddress> Addresses,
    IReadOnlyList<string> Gateways,
    IReadOnlyList<string> DnsServers);
