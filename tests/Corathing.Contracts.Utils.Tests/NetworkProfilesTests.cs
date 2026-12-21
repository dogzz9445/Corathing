using Corathing.Contracts.Bases;
using Corathing.Contracts.Live;
using Corathing.Widgets.Basics.DataSources.NetworkProfiles;
using Corathing.Widgets.Basics.Widgets.ItemLists;

using C = Corathing.Widgets.Basics.DataSources.NetworkProfiles.NetworkProfileCommands;

namespace Corathing.Contracts.Utils.Tests;

public class NetworkProfileCommandsTests
{
    [Theory]
    [InlineData("192.168.0.10", true)]
    [InlineData(" 10.0.0.1 ", true)]
    [InlineData("255.255.255.255", true)]
    [InlineData("256.1.1.1", false)]
    [InlineData("1.2.3", false)]
    [InlineData("1.2.3.4.5", false)]
    [InlineData("a.b.c.d", false)]
    [InlineData("1.2.3.4 & calc", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void Recognizes_ipv4(string? text, bool expected) => Assert.Equal(expected, C.IsIPv4(text));

    [Theory]
    [InlineData("255.255.255.0", 24)]
    [InlineData("255.255.0.0", 16)]
    [InlineData("255.255.255.252", 30)]
    [InlineData("255.255.255.255", 32)]
    public void Reads_prefix_length(string mask, int prefix)
    {
        Assert.True(C.TryGetPrefixLength(mask, out var length));
        Assert.Equal(prefix, length);
        Assert.True(C.IsSubnetMask(mask));
    }

    [Theory]
    [InlineData("255.0.255.0")]
    [InlineData("0.0.0.0")]
    [InlineData("192.168.0.1")]
    public void Rejects_non_contiguous_masks(string mask) => Assert.False(C.IsSubnetMask(mask));

    [Theory]
    [InlineData("이더넷", true)]
    [InlineData("Wi-Fi 2", true)]
    [InlineData("Ethernet\" & calc", false)]
    [InlineData("a|b", false)]
    [InlineData("a%PATH%", false)]
    [InlineData("line\nbreak", false)]
    [InlineData(" ", false)]
    public void Checks_adapter_names(string name, bool expected) => Assert.Equal(expected, C.IsSafeAdapterName(name));

    [Fact]
    public void Validates_profiles()
    {
        Assert.Null(C.Validate(new NetworkProfile { Name = "Home", UseDhcp = true, UseDhcpDns = true }));
        Assert.Null(C.Validate(Static()));
        Assert.Contains("name", C.Validate(new NetworkProfile { UseDhcp = true }));
        Assert.Contains("address", C.Validate(Static(p => p.Address = "300.1.1.1")));
        Assert.Contains("mask", C.Validate(Static(p => p.SubnetMask = "255.0.255.0")));
        Assert.Contains("gateway", C.Validate(Static(p => p.Gateway = "x")));
        Assert.Contains("automatic", C.Validate(Static(p => p.UseDhcpDns = true)));
        Assert.Contains("primary", C.Validate(Static(p => { p.PrimaryDns = null; p.SecondaryDns = "8.8.8.8"; })));
        Assert.Contains("adapter", C.Validate(Static(p => p.Adapter = "x\"y")));
    }

    [Fact]
    public void Builds_static_commands()
    {
        var commands = C.BuildCommands(Static(), "이더넷");
        Assert.Equal(
        new[]
        {
            "netsh interface ipv4 set address name=\"이더넷\" source=static address=192.168.0.10 mask=255.255.255.0 gateway=192.168.0.1",
            "netsh interface ipv4 set dnsservers name=\"이더넷\" source=static address=8.8.8.8 register=primary validate=no",
            "netsh interface ipv4 add dnsservers name=\"이더넷\" address=1.1.1.1 index=2 validate=no",
        }, commands);
        Assert.Equal($"/d /s /c \"{string.Join(" && ", commands)}\"", C.BuildCmdArguments(commands));
    }

    [Fact]
    public void Builds_dhcp_commands_and_clears_dns_without_servers()
    {
        Assert.Equal(
        new[]
        {
            "netsh interface ipv4 set address name=\"Wi-Fi\" source=dhcp",
            "netsh interface ipv4 set dnsservers name=\"Wi-Fi\" source=dhcp",
        }, C.BuildCommands(new NetworkProfile { Name = "Cafe", UseDhcp = true, UseDhcpDns = true }, "Wi-Fi"));

        var noDns = C.BuildCommands(Static(p => { p.Gateway = null; p.PrimaryDns = null; p.SecondaryDns = null; }), "LAN");
        Assert.Equal("netsh interface ipv4 set address name=\"LAN\" source=static address=192.168.0.10 mask=255.255.255.0 gateway=none", noDns[0]);
        Assert.Equal("netsh interface ipv4 set dnsservers name=\"LAN\" source=static address=none", noDns[1]);
    }

    [Fact]
    public void Refuses_to_build_unsafe_commands()
    {
        Assert.Throws<ArgumentException>(() => C.BuildCommands(Static(), "LAN\" & calc & \""));
        Assert.Throws<ArgumentException>(() => C.BuildCommands(Static(p => p.Address = "1.1.1.1 & calc"), "LAN"));
    }

    [Fact]
    public void Matches_current_settings()
    {
        var config = Adapter("LAN", dhcp: false, address: "192.168.0.10", gateway: "192.168.0.1");
        Assert.True(C.Matches(Static(), config));
        Assert.False(C.Matches(Static(p => p.Address = "192.168.0.11"), config));
        Assert.False(C.Matches(Static(p => p.Gateway = null), config));
        Assert.False(C.Matches(new NetworkProfile { Name = "x", UseDhcp = true }, config));
        Assert.True(C.Matches(new NetworkProfile { Name = "x", UseDhcp = true }, Adapter("LAN", dhcp: true)));
    }

    [Fact]
    public void Picks_adapters()
    {
        IReadOnlyList<NetworkAdapterConfig> adapters =
        [
            Adapter("vEthernet", dhcp: true, up: true, gateway: null),
            Adapter("Wi-Fi", dhcp: true, up: true, gateway: "10.0.0.1"),
            Adapter("LAN", dhcp: true, up: false),
        ];
        Assert.Equal("Wi-Fi", C.PickAdapter(adapters, null));
        Assert.Equal("LAN", C.PickAdapter(adapters, "lan"));
        Assert.Equal("Unknown", C.PickAdapter(adapters, "Unknown"));
        Assert.Null(C.PickAdapter([], null));
    }

    [Fact]
    public void Fields_round_trip_and_partial_updates()
    {
        var profile = Static();
        var copy = new NetworkProfile();
        Assert.Null(C.ApplyFields(copy, C.ToFields(profile)));
        Assert.Equal(C.ToFields(profile), C.ToFields(copy));

        Assert.Null(C.ApplyFields(copy, new Dictionary<string, string> { [C.AddressField] = "192.168.0.20" }));
        Assert.Equal("192.168.0.20", copy.Address);
        Assert.Equal("255.255.255.0", copy.SubnetMask);

        Assert.NotNull(C.ApplyFields(copy, new Dictionary<string, string> { [C.DhcpField] = "maybe" }));
    }

    [Fact]
    public void Describes_profiles()
    {
        Assert.Equal("192.168.0.10/24 · gw 192.168.0.1", C.Describe(Static()));
        Assert.Equal("DHCP · Wi-Fi", C.Describe(new NetworkProfile { Name = "x", UseDhcp = true, Adapter = "Wi-Fi" }));
        Assert.Equal("profile3", C.NextId(["profile1", "Profile2", "office"]));
    }

    internal static NetworkProfile Static(Action<NetworkProfile>? change = null)
    {
        var profile = new NetworkProfile
        {
            Id = "office",
            Name = "Office",
            Address = "192.168.0.10",
            SubnetMask = "255.255.255.0",
            Gateway = "192.168.0.1",
            PrimaryDns = "8.8.8.8",
            SecondaryDns = "1.1.1.1",
        };
        change?.Invoke(profile);
        return profile;
    }

    internal static NetworkAdapterConfig Adapter(string name, bool dhcp, bool up = true, string? address = null, string? gateway = null)
        => new(name, null, up, dhcp,
            address == null ? [] : [new NetworkAdapterAddress(address, "255.255.255.0")],
            gateway == null ? [] : [gateway],
            []);
}

public class NetworkProfilesDataSourceTests
{
    private sealed class FakeConfigurator : INetworkConfigurator
    {
        public NetworkAdapterConfig Lan { get; set; } = NetworkProfileCommandsTests.Adapter("LAN", dhcp: true, gateway: "192.168.0.1");

        public List<IReadOnlyList<string>> Applied { get; } = new();

        public LiveActionResult NextResult { get; set; } = LiveActionResult.Ok();

        public IReadOnlyList<NetworkAdapterConfig> ReadAdapters() => [Lan];

        public Task<LiveActionResult> ApplyAsync(IReadOnlyList<string> netshCommands, CancellationToken cancellationToken)
        {
            Applied.Add(netshCommands);
            if (NextResult.Success)
            {
                // 적용된 것처럼 어댑터 설정을 바꾼다.
                Lan = netshCommands[0].Contains("source=dhcp")
                    ? NetworkProfileCommandsTests.Adapter("LAN", dhcp: true, gateway: "192.168.0.1")
                    : NetworkProfileCommandsTests.Adapter("LAN", dhcp: false, address: "192.168.0.10", gateway: "192.168.0.1");
            }
            return Task.FromResult(NextResult);
        }
    }

    private static (NetworkProfilesDataSourceContext Context, FakeConfigurator Fake, NetworkProfilesDataSourceOption Option) Create()
    {
        var fake = new FakeConfigurator();
        var option = new NetworkProfilesDataSourceOption
        {
            Profiles =
            [
                NetworkProfileCommandsTests.Static(),
                new NetworkProfile { Id = "home", Name = "Home", UseDhcp = true, UseDhcpDns = true },
            ],
        };
        var context = new NetworkProfilesDataSourceContext { Configurator = fake, VerifyDelay = TimeSpan.Zero };
        context.OnStateChanged(new DataSourceState { CoreSettings = new DataSourceCoreState(), CustomSettigns = option });
        return (context, fake, option);
    }

    [Fact]
    public void Exposes_profiles_as_items_with_active_state()
    {
        var (context, _, _) = Create();
        var collection = Assert.Single(context.Collections);
        Assert.Equal(NetworkProfilesDataSourceContext.CollectionId, collection.Id);
        Assert.True(collection.Editable);
        Assert.Equal(LiveActions.Apply, collection.ItemActions[0]);

        var items = context.GetItems(collection.Id);
        Assert.Equal(new[] { "office", "home" }, items.Select(i => i.Id));
        Assert.False(items[0].IsActive);
        Assert.True(items[1].IsActive);
        Assert.Equal("Home", context.GetLatest(NetworkProfilesDataSourceContext.ActivePoint)?.Text);
        Assert.Equal("LAN", context.GetLatest(NetworkProfilesDataSourceContext.AdapterPoint)?.Text);
        Assert.Empty(context.GetItems("other"));
    }

    [Fact]
    public async Task Applies_a_profile_and_reports_the_new_active_item()
    {
        var (context, fake, _) = Create();
        var changes = 0;
        context.ItemsChanged += (_, _) => changes++;

        var result = await context.InvokeAsync(LiveActions.Apply, new Dictionary<string, string> { [LiveActions.ItemArgument] = "office" });

        Assert.True(result.Success, result.Message);
        Assert.Contains("applied to LAN", result.Message);
        var commands = Assert.Single(fake.Applied);
        Assert.StartsWith("netsh interface ipv4 set address name=\"LAN\" source=static", commands[0]);
        Assert.True(context.GetItems("profiles")[0].IsActive);
        Assert.Equal("Office", context.GetLatest(NetworkProfilesDataSourceContext.ActivePoint)?.Text);
        Assert.True(changes > 0);
    }

    [Fact]
    public async Task Reports_a_failed_apply()
    {
        var (context, fake, _) = Create();
        fake.NextResult = LiveActionResult.Fail("the administrator prompt was cancelled.");
        var result = await context.InvokeAsync(LiveActions.Apply, new Dictionary<string, string> { [LiveActions.ItemArgument] = "office" });
        Assert.False(result.Success);
        Assert.Contains("cancelled", result.Message);

        var missing = await context.InvokeAsync(LiveActions.Apply, new Dictionary<string, string> { [LiveActions.ItemArgument] = "nope" });
        Assert.False(missing.Success);
        Assert.Contains("office, home", missing.Message);
    }

    [Fact]
    public async Task Adds_updates_duplicates_and_removes_profiles()
    {
        var (context, _, option) = Create();

        var added = await context.InvokeAsync(LiveActions.Add, new Dictionary<string, string>
        {
            [LiveActions.CollectionArgument] = "profiles",
            [C.NameField] = "Lab",
            [C.AddressField] = "10.0.0.5",
            [C.MaskField] = "255.0.0.0",
        });
        Assert.True(added.Success, added.Message);
        Assert.Equal("profile1", option.Profiles[2].Id);
        Assert.Equal("Lab", option.Profiles[2].Name);

        var invalid = await context.InvokeAsync(LiveActions.Add, new Dictionary<string, string> { [C.NameField] = "Bad", [C.AddressField] = "x" });
        Assert.False(invalid.Success);
        Assert.Equal(3, option.Profiles.Count);

        var updated = await context.InvokeAsync(LiveActions.Update, new Dictionary<string, string>
        {
            [LiveActions.ItemArgument] = "profile1",
            [C.GatewayField] = "10.0.0.1",
        });
        Assert.True(updated.Success, updated.Message);
        Assert.Equal("10.0.0.1", option.Profiles[2].Gateway);
        Assert.Equal("10.0.0.5", option.Profiles[2].Address);

        var rejected = await context.InvokeAsync(LiveActions.Update, new Dictionary<string, string>
        {
            [LiveActions.ItemArgument] = "profile1",
            [C.MaskField] = "1.2.3.4",
        });
        Assert.False(rejected.Success);
        Assert.Equal("255.0.0.0", option.Profiles[2].SubnetMask);

        var duplicated = await context.InvokeAsync(LiveActions.Duplicate, new Dictionary<string, string> { [LiveActions.ItemArgument] = "office" });
        Assert.True(duplicated.Success, duplicated.Message);
        Assert.Equal("Office (copy)", option.Profiles[1].Name);
        Assert.Equal("profile2", option.Profiles[1].Id);

        var removed = await context.InvokeAsync(LiveActions.Remove, new Dictionary<string, string> { [LiveActions.ItemArgument] = "home" });
        Assert.True(removed.Success, removed.Message);
        Assert.DoesNotContain(option.Profiles, p => p.Id == "home");
    }

    [Fact]
    public async Task Captures_current_adapter_settings()
    {
        var (context, fake, option) = Create();
        fake.Lan = NetworkProfileCommandsTests.Adapter("LAN", dhcp: false, address: "172.16.0.9", gateway: "172.16.0.1");

        var result = await context.InvokeAsync(NetworkProfilesDataSourceContext.CaptureAction);

        Assert.True(result.Success, result.Message);
        var captured = option.Profiles[^1];
        Assert.Equal("LAN", captured.Adapter);
        Assert.Equal("172.16.0.9", captured.Address);
        Assert.Equal("172.16.0.1", captured.Gateway);
        Assert.False(captured.UseDhcp);
        Assert.True(context.GetItems("profiles")[^1].IsActive);
    }

    [Fact]
    public void List_widget_type_name_matches_the_widget()
        => Assert.EndsWith(".ItemLists.ItemListWidgetContext", ItemListOption.WidgetContextTypeName);
}
