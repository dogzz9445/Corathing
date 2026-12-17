using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

using Corathing.Contracts.Attributes;
using Corathing.Contracts.Bases;
using Corathing.Contracts.Configurations;
using Corathing.Contracts.Entries;
using Corathing.Contracts.Services;
using Corathing.Contracts.Utils.Manifests;
using Corathing.Contracts.Utils.Secrets;
using Corathing.Widgets.Basics.DataSources.HttpDevices;
using Corathing.Widgets.Basics.DataSources.Obs;

namespace Corathing.Contracts.Utils.Tests;

/// <summary>
/// 리눅스에서도 도는 가짜 감싸기. 진짜(DPAPI)는 <see cref="DpapiSecretServiceTests"/> 가 Windows 에서 확인한다.
/// </summary>
public sealed class FakeSecretService : ISecretService
{
    public const string Scheme = SecretOptions.Prefix + "test:";

    public int ProtectCalls { get; private set; }

    public string Protect(string value)
    {
        if (SecretOptions.IsProtected(value))
            return value;
        ProtectCalls++;
        return Scheme + Convert.ToBase64String(Encoding.UTF8.GetBytes(value));
    }

    public string? Unprotect(string value)
    {
        if (!SecretOptions.IsProtected(value))
            return value;
        if (!value.StartsWith(Scheme, StringComparison.Ordinal))
            return null;
        return Encoding.UTF8.GetString(Convert.FromBase64String(value[Scheme.Length..]));
    }
}

public class PanelWidgetContext { }

public class PanelOption
{
    [ReferenceCoraDataSourceProperty(typeof(ObsDataSourceContext))]
    public Guid? ObsId { get; set; }

    [ReferenceCoraDataSourceProperty(typeof(HttpDeviceDataSourceContext))]
    public Guid? DeviceId { get; set; }
}

public class SecretOptionsTests
{
    private static readonly FakeSecretService Secrets = new();

    private static WidgetTypeRegistry Widgets => new(new ICoraWidgetInfo[]
    {
        new CoraWidgetInfo
        {
            WidgetContextType = typeof(PanelWidgetContext),
            WidgetCustomSettingsType = typeof(PanelOption),
            Name = "Panel",
            DefaultTitle = "Panel",
            DefaultColumnSpan = 2,
            DefaultRowSpan = 2,
            MinimumColumnSpan = 1,
            MinimumRowSpan = 1,
            MaximumColumnSpan = 16,
            MaximumRowSpan = 16,
        },
    });

    private static DataSourceTypeRegistry DataSources => new(new ICoraDataSourceInfo[]
    {
        new CoraDataSourceInfo { DataSourceType = typeof(ObsDataSourceContext), OptionType = typeof(ObsDataSourceOption), Name = "OBS", DefaultTitle = "OBS" },
        new CoraDataSourceInfo { DataSourceType = typeof(HttpDeviceDataSourceContext), OptionType = typeof(HttpDeviceDataSourceOption), Name = "HTTP device", DefaultTitle = "HTTP device" },
    });

    private static Type? OptionType(string? typeName)
        => typeName == typeof(ObsDataSourceContext).FullName ? typeof(ObsDataSourceOption)
         : typeName == typeof(HttpDeviceDataSourceContext).FullName ? typeof(HttpDeviceDataSourceOption)
         : null;

    private const string Yaml = """
        dataSources:
          - { key: obs, type: Obs, options: { host: 10.0.0.2, password: obs-pw } }
          - key: ha
            type: HttpDevice
            options:
              baseUrl: "http://ha.local:8123"
              headers: { Authorization: "Bearer long-token", X-Extra: "1" }
        projects:
          - name: P
            workflows:
              - name: W
                widgets:
                  - { type: Panel, options: { obsId: "@obs", deviceId: "@ha" } }
        """;

    private static AppDashboardState Import(string yaml, AppDashboardState? into = null, LayoutImportMode mode = LayoutImportMode.Replace)
    {
        var diagnostics = new List<LayoutDiagnostic>();
        var manifest = LayoutManifestSerializer.Read(yaml, LayoutManifestFormat.Yaml, diagnostics);
        Assert.True(manifest != null, string.Join("\n", diagnostics));
        var result = new LayoutManifestConverter(Widgets, DataSources).ToState(manifest!);
        Assert.False(result.HasErrors, string.Join("\n", result.Diagnostics));
        var dashboard = into ?? new AppDashboardState();
        result.ApplyTo(dashboard, mode);
        return dashboard;
    }

    /// <summary>앱이 저장하는 것처럼: 기본 직렬화 → 비밀 값 감싸기.</summary>
    private static JsonObject Save(AppDashboardState dashboard)
    {
        var node = JsonSerializer.SerializeToNode(dashboard)!.AsObject();
        SecretOptions.ProtectDashboard(node, OptionType, _ => null, Secrets);
        return node;
    }

    /// <summary>앱이 다시 읽는 것처럼: 옵션은 JsonElement 로 남는다.</summary>
    private static AppDashboardState Load(JsonObject saved)
        => saved.Deserialize<AppDashboardState>()!;

    private static T Typed<T>(object? customSettings) where T : class
        => customSettings as T ?? JsonSerializer.Deserialize<T>(JsonSerializer.Serialize(customSettings))!;

    private static DataSourceState Find<TContext>(AppDashboardState dashboard)
        => dashboard.DataSources.Single(d => d.CoreSettings.TypeName == typeof(TContext).FullName);

    [Fact]
    public void Obs_password_and_http_headers_are_marked_secret()
    {
        Assert.Equal(new[] { "Password" }, SecretOptions.SecretProperties(typeof(ObsDataSourceOption)).Select(p => p.Name));
        Assert.Equal(new[] { "Headers" }, SecretOptions.SecretProperties(typeof(HttpDeviceDataSourceOption)).Select(p => p.Name));
    }

    [Fact]
    public void Saved_state_has_no_plain_secret_and_other_options_stay_readable()
    {
        var saved = Save(Import(Yaml)).ToJsonString();

        Assert.DoesNotContain("obs-pw", saved);
        Assert.DoesNotContain("long-token", saved);
        Assert.Contains("10.0.0.2", saved);
        Assert.Contains("http://ha.local:8123", saved);
        Assert.Contains("\"Authorization\"", saved); // 헤더 이름은 남고 값만 감싼다
        Assert.Contains(FakeSecretService.Scheme, saved);
    }

    [Fact]
    public void Saving_twice_does_not_wrap_again()
    {
        var first = Save(Import(Yaml));
        var again = first.DeepClone().AsObject();
        SecretOptions.ProtectDashboard(again, OptionType, _ => null, Secrets);

        Assert.Equal(first.ToJsonString(), again.ToJsonString());
    }

    [Fact]
    public void Loaded_options_are_unwrapped_back_to_plain_values()
    {
        var loaded = Load(Save(Import(Yaml)));

        var obs = Typed<ObsDataSourceOption>(Find<ObsDataSourceContext>(loaded).CustomSettigns);
        var http = Typed<HttpDeviceDataSourceOption>(Find<HttpDeviceDataSourceContext>(loaded).CustomSettigns);
        Assert.Equal(0, SecretOptions.Unprotect(obs, Secrets));
        Assert.Equal(0, SecretOptions.Unprotect(http, Secrets));

        Assert.Equal("obs-pw", obs.Password);
        Assert.Equal("Bearer long-token", http.Headers!["Authorization"]);
        Assert.Equal("1", http.Headers!["X-Extra"]);
    }

    [Fact]
    public void Old_state_file_with_plain_secrets_still_loads_and_is_wrapped_on_next_save()
    {
        // 이 수정 전 저장 파일: 비밀 값이 평문
        var old = JsonSerializer.SerializeToNode(Import(Yaml))!.AsObject();
        var loaded = Load(old);

        var obs = Typed<ObsDataSourceOption>(Find<ObsDataSourceContext>(loaded).CustomSettigns);
        SecretOptions.Unprotect(obs, Secrets);
        Assert.Equal("obs-pw", obs.Password);

        // 옵션이 JsonElement 인 채로(데이터소스를 아직 안 열었어도) 다음 저장에서 감싼다.
        var resaved = Save(loaded).ToJsonString();
        Assert.DoesNotContain("obs-pw", resaved);
        Assert.DoesNotContain("long-token", resaved);
    }

    [Fact]
    public void Value_that_cannot_be_unwrapped_is_cleared()
    {
        var obs = new ObsDataSourceOption { Password = SecretOptions.Prefix + "dpapi:v1:from-another-pc" };
        var http = new HttpDeviceDataSourceOption
        {
            Headers = new() { ["Authorization"] = SecretOptions.Prefix + "dpapi:v1:x", ["Accept"] = "application/json" },
        };

        Assert.Equal(1, SecretOptions.Unprotect(obs, Secrets));
        Assert.Equal(1, SecretOptions.Unprotect(http, Secrets));
        Assert.Null(obs.Password);
        Assert.Equal(new[] { "Accept" }, http.Headers.Keys);
    }

    [Fact]
    public void Unknown_data_source_type_is_left_as_is()
    {
        var dashboard = new AppDashboardState();
        dashboard.DataSources.Add(new DataSourceState
        {
            Id = Guid.NewGuid(),
            CoreSettings = new DataSourceCoreState { TypeName = "Other.Plugin.SecretDataSourceContext" },
            CustomSettigns = new ObsDataSourceOption { Password = "kept" },
        });

        Assert.Contains("kept", Save(dashboard).ToJsonString());
    }

    [Fact]
    public void Export_leaves_out_secrets_whether_options_are_typed_or_loaded_from_file()
    {
        var converter = new LayoutManifestConverter(Widgets, DataSources);
        var dashboard = Import(Yaml);

        foreach (var source in new[] { dashboard, Load(Save(dashboard)) })
        {
            var text = LayoutManifestSerializer.Write(converter.ToManifest(source), LayoutManifestFormat.Yaml);
            Assert.DoesNotContain("obs-pw", text);
            Assert.DoesNotContain("long-token", text);
            Assert.DoesNotContain(SecretOptions.Prefix, text);
            Assert.DoesNotContain("password", text);
            Assert.DoesNotContain("headers", text);
            Assert.Contains("10.0.0.2", text);
            Assert.Contains("http://ha.local:8123", text);
        }
    }

    [Fact]
    public void Reimporting_an_export_keeps_the_saved_secrets()
    {
        var converter = new LayoutManifestConverter(Widgets, DataSources);
        // 앱을 껐다 켠 상태: 옵션은 감싼 값이 든 JsonElement
        var dashboard = Load(Save(Import(Yaml)));
        var exported = LayoutManifestSerializer.Write(converter.ToManifest(dashboard), LayoutManifestFormat.Yaml);

        var edited = exported.Replace("10.0.0.2", "10.0.0.3");
        Import(edited, dashboard, LayoutImportMode.Merge);

        var obs = Typed<ObsDataSourceOption>(Find<ObsDataSourceContext>(dashboard).CustomSettigns);
        var http = Typed<HttpDeviceDataSourceOption>(Find<HttpDeviceDataSourceContext>(dashboard).CustomSettigns);
        SecretOptions.Unprotect(obs, Secrets);
        SecretOptions.Unprotect(http, Secrets);

        Assert.Equal("10.0.0.3", obs.Host);
        Assert.Equal("obs-pw", obs.Password);
        Assert.Equal("Bearer long-token", http.Headers!["Authorization"]);
        Assert.Single(dashboard.DataSources, d => d.CoreSettings.TypeName == typeof(ObsDataSourceContext).FullName);
    }

    [Fact]
    public void Secret_written_in_the_manifest_replaces_the_saved_one()
    {
        var dashboard = Import(Yaml);
        var obsId = Find<ObsDataSourceContext>(dashboard).Id;

        Import($"dataSources:\n  - {{ key: obs, id: {obsId}, type: Obs, options: {{ password: new-pw }} }}\n", dashboard, LayoutImportMode.Merge);

        Assert.Equal("new-pw", Typed<ObsDataSourceOption>(Find<ObsDataSourceContext>(dashboard).CustomSettigns).Password);
    }

    [Fact]
    public void Catalog_marks_secret_options_write_only()
    {
        var catalog = WidgetCatalog.Build(Widgets, DataSources);
        var obs = catalog["dataSources"]!.AsArray().Single(d => (string)d!["type"]! == "Obs")!;
        var password = obs["optionsSchema"]!["properties"]!["password"]!;

        Assert.True((bool)password["writeOnly"]!);
        Assert.Null(obs["optionsSchema"]!["properties"]!["host"]!["writeOnly"]);
        Assert.Null(obs["defaultOptions"]!["password"]);
    }
}

public class DpapiSecretServiceTests
{
    [Fact]
    public void Round_trips_for_the_current_windows_user_and_rejects_tampering()
    {
        if (!OperatingSystem.IsWindows())
        {
            Assert.Skip("DPAPI is only on Windows (CI runs this on windows-latest).");
            return;
        }

        var service = new DpapiSecretService();
        var wrapped = service.Protect("Bearer 토큰 123");

        Assert.StartsWith(DpapiSecretService.Scheme, wrapped);
        Assert.DoesNotContain("토큰", wrapped);
        Assert.Equal(wrapped, service.Protect(wrapped));
        Assert.Equal("Bearer 토큰 123", service.Unprotect(wrapped));
        Assert.Equal("plain", service.Unprotect("plain"));

        var payload = Convert.FromBase64String(wrapped[DpapiSecretService.Scheme.Length..]);
        payload[^1] ^= 0xFF;
        Assert.Null(service.Unprotect(DpapiSecretService.Scheme + Convert.ToBase64String(payload)));
        Assert.Null(service.Unprotect(DpapiSecretService.Scheme + "not base64!"));
        Assert.Null(service.Unprotect(SecretOptions.Prefix + "future:v9:abc"));
    }
}
