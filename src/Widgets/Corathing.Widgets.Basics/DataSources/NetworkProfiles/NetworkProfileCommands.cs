using System.Globalization;
using System.Text.RegularExpressions;

namespace Corathing.Widgets.Basics.DataSources.NetworkProfiles;

/// <summary>
/// 네트워크 프로파일의 검사, netsh 명령 만들기, 지금 설정과 비교, 항목 필드 변환.
/// Windows 에 의존하지 않아 리눅스 테스트에서 검증한다 (테스트 csproj 의 Linked 항목).
/// </summary>
public static partial class NetworkProfileCommands
{
    // 항목 필드 id. 액션 인자 이름으로도 그대로 쓴다.
    public const string NameField = "name";
    public const string AdapterField = "adapter";
    public const string DhcpField = "dhcp";
    public const string AddressField = "address";
    public const string MaskField = "mask";
    public const string GatewayField = "gateway";
    public const string DnsDhcpField = "dnsDhcp";
    public const string PrimaryDnsField = "dns1";
    public const string SecondaryDnsField = "dns2";

    [GeneratedRegex(@"^(\d{1,3})\.(\d{1,3})\.(\d{1,3})\.(\d{1,3})$")]
    private static partial Regex IPv4Pattern();

    public static bool IsIPv4(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
            return false;
        var match = IPv4Pattern().Match(text.Trim());
        if (!match.Success)
            return false;
        for (var i = 1; i <= 4; i++)
        {
            if (!int.TryParse(match.Groups[i].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var octet) || octet > 255)
                return false;
        }
        return true;
    }

    /// <summary>
    /// 255.255.255.0 처럼 앞에서부터 1 이 이어지는 마스크. 0.0.0.0 은 받지 않는다.
    /// </summary>
    public static bool IsSubnetMask(string? text) => TryGetPrefixLength(text, out var prefix) && prefix > 0;

    public static bool TryGetPrefixLength(string? mask, out int prefixLength)
    {
        prefixLength = 0;
        if (!IsIPv4(mask))
            return false;
        uint bits = 0;
        foreach (var part in mask!.Trim().Split('.'))
            bits = (bits << 8) | uint.Parse(part, CultureInfo.InvariantCulture);
        var seenZero = false;
        for (var i = 31; i >= 0; i--)
        {
            var one = (bits >> i & 1) == 1;
            if (one && seenZero)
                return false;
            if (one)
                prefixLength++;
            else
                seenZero = true;
        }
        return true;
    }

    /// <summary>
    /// 명령줄에 그대로 들어가므로 따옴표와 cmd 특수 문자, 제어 문자를 받지 않는다.
    /// </summary>
    public static bool IsSafeAdapterName(string? name)
    {
        if (string.IsNullOrWhiteSpace(name) || name.Length > 256)
            return false;
        foreach (var c in name)
        {
            if (char.IsControl(c) || c is '"' or '&' or '|' or '<' or '>' or '^' or '%' or '!')
                return false;
        }
        return true;
    }

    /// <summary>
    /// 저장·적용할 수 있는 프로파일인지. 문제가 없으면 null.
    /// </summary>
    public static string? Validate(NetworkProfile profile)
    {
        if (string.IsNullOrWhiteSpace(profile.Name))
            return "name is required.";
        if (!string.IsNullOrWhiteSpace(profile.Adapter) && !IsSafeAdapterName(profile.Adapter))
            return $"adapter name '{profile.Adapter}' has characters that cannot be used (\" & | < > ^ % !).";

        if (!profile.UseDhcp)
        {
            if (!IsIPv4(profile.Address))
                return $"address '{profile.Address}' is not an IPv4 address.";
            if (!IsSubnetMask(profile.SubnetMask))
                return $"mask '{profile.SubnetMask}' is not a subnet mask (e.g. 255.255.255.0).";
            if (!string.IsNullOrWhiteSpace(profile.Gateway) && !IsIPv4(profile.Gateway))
                return $"gateway '{profile.Gateway}' is not an IPv4 address.";
            if (profile.UseDhcpDns)
                return "DNS can be automatic only when the address is automatic (DHCP).";
        }

        if (!profile.UseDhcpDns)
        {
            if (!string.IsNullOrWhiteSpace(profile.PrimaryDns) && !IsIPv4(profile.PrimaryDns))
                return $"DNS '{profile.PrimaryDns}' is not an IPv4 address.";
            if (!string.IsNullOrWhiteSpace(profile.SecondaryDns) && !IsIPv4(profile.SecondaryDns))
                return $"DNS '{profile.SecondaryDns}' is not an IPv4 address.";
            if (string.IsNullOrWhiteSpace(profile.PrimaryDns) && !string.IsNullOrWhiteSpace(profile.SecondaryDns))
                return "set the primary DNS before the secondary one.";
        }
        return null;
    }

    /// <summary>
    /// 어댑터에 프로파일을 적용하는 netsh 명령들. 먼저 <see cref="Validate"/> 와 <see cref="IsSafeAdapterName"/> 을 통과해야 한다.
    /// </summary>
    public static IReadOnlyList<string> BuildCommands(NetworkProfile profile, string adapter)
    {
        if (!IsSafeAdapterName(adapter))
            throw new ArgumentException($"unsafe adapter name '{adapter}'", nameof(adapter));
        if (Validate(profile) is { } error)
            throw new ArgumentException(error, nameof(profile));

        var name = $"name=\"{adapter.Trim()}\"";
        var commands = new List<string>();
        if (profile.UseDhcp)
        {
            commands.Add($"netsh interface ipv4 set address {name} source=dhcp");
        }
        else
        {
            var gateway = string.IsNullOrWhiteSpace(profile.Gateway) ? "none" : profile.Gateway.Trim();
            commands.Add($"netsh interface ipv4 set address {name} source=static address={profile.Address!.Trim()} mask={profile.SubnetMask!.Trim()} gateway={gateway}");
        }

        if (profile.UseDhcpDns)
        {
            commands.Add($"netsh interface ipv4 set dnsservers {name} source=dhcp");
        }
        else if (string.IsNullOrWhiteSpace(profile.PrimaryDns))
        {
            commands.Add($"netsh interface ipv4 set dnsservers {name} source=static address=none");
        }
        else
        {
            commands.Add($"netsh interface ipv4 set dnsservers {name} source=static address={profile.PrimaryDns.Trim()} register=primary validate=no");
            if (!string.IsNullOrWhiteSpace(profile.SecondaryDns))
                commands.Add($"netsh interface ipv4 add dnsservers {name} address={profile.SecondaryDns.Trim()} index=2 validate=no");
        }
        return commands;
    }

    /// <summary>
    /// 관리자 권한 창 하나로 돌리기 위해 cmd 에 넘길 인자. 앞 명령이 실패하면 멈춘다 (종료 코드 = 실패한 명령의 것).
    /// </summary>
    public static string BuildCmdArguments(IReadOnlyList<string> commands)
        => $"/d /s /c \"{string.Join(" && ", commands)}\"";

    /// <summary>
    /// 어댑터의 지금 설정이 프로파일과 같은지. IP 주소·마스크·게이트웨이만 비교한다 (DNS 는 보지 않음).
    /// </summary>
    public static bool Matches(NetworkProfile profile, NetworkAdapterConfig config)
    {
        if (profile.UseDhcp)
            return config.DhcpEnabled;
        if (config.DhcpEnabled)
            return false;
        var address = profile.Address?.Trim();
        var mask = profile.SubnetMask?.Trim();
        if (!config.Addresses.Any(a => a.Address == address && a.SubnetMask == mask))
            return false;
        return string.IsNullOrWhiteSpace(profile.Gateway)
            ? config.Gateways.Count == 0
            : config.Gateways.Contains(profile.Gateway.Trim());
    }

    /// <summary>
    /// 프로파일에 어댑터가 없으면 <paramref name="preferred"/>, 그것도 없으면 게이트웨이가 있는 켜진 어댑터 → 켜진 어댑터 → 첫 어댑터.
    /// </summary>
    public static string? PickAdapter(IReadOnlyList<NetworkAdapterConfig> adapters, string? preferred)
    {
        if (!string.IsNullOrWhiteSpace(preferred))
        {
            var exact = adapters.FirstOrDefault(a => string.Equals(a.Name, preferred.Trim(), StringComparison.OrdinalIgnoreCase));
            return exact?.Name ?? preferred.Trim();
        }
        return (adapters.FirstOrDefault(a => a.IsUp && a.Gateways.Count > 0)
            ?? adapters.FirstOrDefault(a => a.IsUp)
            ?? adapters.FirstOrDefault())?.Name;
    }

    public static NetworkAdapterConfig? FindAdapter(IReadOnlyList<NetworkAdapterConfig> adapters, string? name)
        => name == null ? null : adapters.FirstOrDefault(a => string.Equals(a.Name, name, StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// 어댑터의 지금 설정을 프로파일로 (IPMate 의 자동 등록).
    /// </summary>
    public static NetworkProfile FromConfig(NetworkAdapterConfig config, string id, string name)
    {
        var address = config.Addresses.FirstOrDefault();
        return new NetworkProfile
        {
            Id = id,
            Name = name,
            Adapter = config.Name,
            UseDhcp = config.DhcpEnabled,
            Address = config.DhcpEnabled ? null : address?.Address,
            SubnetMask = config.DhcpEnabled ? null : address?.SubnetMask,
            Gateway = config.DhcpEnabled ? null : config.Gateways.FirstOrDefault(),
            UseDhcpDns = config.DhcpEnabled,
            PrimaryDns = config.DhcpEnabled ? null : config.DnsServers.ElementAtOrDefault(0),
            SecondaryDns = config.DhcpEnabled ? null : config.DnsServers.ElementAtOrDefault(1),
        };
    }

    public static Dictionary<string, string> ToFields(NetworkProfile profile) => new(StringComparer.Ordinal)
    {
        [NameField] = profile.Name,
        [AdapterField] = profile.Adapter ?? "",
        [DhcpField] = profile.UseDhcp ? "true" : "false",
        [AddressField] = profile.Address ?? "",
        [MaskField] = profile.SubnetMask ?? "",
        [GatewayField] = profile.Gateway ?? "",
        [DnsDhcpField] = profile.UseDhcpDns ? "true" : "false",
        [PrimaryDnsField] = profile.PrimaryDns ?? "",
        [SecondaryDnsField] = profile.SecondaryDns ?? "",
    };

    /// <summary>
    /// 인자에 있는 필드만 프로파일에 넣는다 (없는 필드는 그대로). 참거짓을 해석하지 못하면 이유를 돌려준다.
    /// </summary>
    public static string? ApplyFields(NetworkProfile profile, IReadOnlyDictionary<string, string> fields)
    {
        if (fields.TryGetValue(NameField, out var name))
            profile.Name = name.Trim();
        if (fields.TryGetValue(AdapterField, out var adapter))
            profile.Adapter = Blank(adapter);
        if (fields.TryGetValue(DhcpField, out var dhcp))
        {
            if (!TryParseBoolean(dhcp, out var value))
                return $"{DhcpField}: '{dhcp}' is not true/false.";
            profile.UseDhcp = value;
        }
        if (fields.TryGetValue(AddressField, out var address))
            profile.Address = Blank(address);
        if (fields.TryGetValue(MaskField, out var mask))
            profile.SubnetMask = Blank(mask);
        if (fields.TryGetValue(GatewayField, out var gateway))
            profile.Gateway = Blank(gateway);
        if (fields.TryGetValue(DnsDhcpField, out var dnsDhcp))
        {
            if (!TryParseBoolean(dnsDhcp, out var value))
                return $"{DnsDhcpField}: '{dnsDhcp}' is not true/false.";
            profile.UseDhcpDns = value;
        }
        if (fields.TryGetValue(PrimaryDnsField, out var dns1))
            profile.PrimaryDns = Blank(dns1);
        if (fields.TryGetValue(SecondaryDnsField, out var dns2))
            profile.SecondaryDns = Blank(dns2);
        return null;
    }

    /// <summary>
    /// 목록 한 줄의 부제: "DHCP" 또는 "192.168.0.10/24 · gw 192.168.0.1", 어댑터가 있으면 뒤에 붙인다.
    /// </summary>
    public static string Describe(NetworkProfile profile)
    {
        string text;
        if (profile.UseDhcp)
        {
            text = "DHCP";
        }
        else
        {
            text = TryGetPrefixLength(profile.SubnetMask, out var prefix)
                ? $"{profile.Address}/{prefix}"
                : profile.Address ?? "";
            if (!string.IsNullOrWhiteSpace(profile.Gateway))
                text += $" · gw {profile.Gateway}";
        }
        if (!string.IsNullOrWhiteSpace(profile.Adapter))
            text += $" · {profile.Adapter}";
        return text;
    }

    public static string NextId(IEnumerable<string> existing)
    {
        var used = new HashSet<string>(existing, StringComparer.OrdinalIgnoreCase);
        var index = 1;
        while (used.Contains($"profile{index}"))
            index++;
        return $"profile{index}";
    }

    private static bool TryParseBoolean(string text, out bool value)
    {
        switch (text.Trim().ToLowerInvariant())
        {
            case "true" or "1" or "yes" or "on":
                value = true;
                return true;
            case "false" or "0" or "no" or "off" or "":
                value = false;
                return true;
            default:
                value = false;
                return false;
        }
    }

    private static string? Blank(string? text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();
}
