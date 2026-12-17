using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Schema;

using Corathing.Contracts.Entries;
using Corathing.Contracts.Services;
using Corathing.Contracts.Utils.Secrets;

namespace Corathing.Contracts.Utils.Manifests;

/// <summary>
/// 현재 로드된 위젯/데이터소스의 "카탈로그" 를 만든다. AI/스킬이 매니페스트를 작성할 때 참고하는 계약서:
/// - type        : 매니페스트에 쓸 키
/// - 이름/설명   : 언어별
/// - 크기        : 기본/최소/최대 (칸)
/// - optionsSchema : 옵션 JSON Schema (매니페스트와 같은 camelCase/enum 문자열 규칙)
/// - dataSourceReferences : 데이터소스를 가리키는 옵션과 거기에 쓸 수 있는 데이터소스 타입
/// 위젯 패키지가 추가되면 카탈로그도 자동으로 늘어나므로, 스킬은 고정된 위젯 목록을 들고 있을 필요가 없다.
/// </summary>
public static class WidgetCatalog
{
    public const string CurrentApiVersion = "corathing.catalog/v1";

    public static JsonObject Build(WidgetTypeRegistry registry, DataSourceTypeRegistry? dataSources = null)
    {
        ArgumentNullException.ThrowIfNull(registry);
        dataSources ??= DataSourceTypeRegistry.Empty;

        var widgets = new JsonArray();
        foreach (var info in registry.All.OrderBy(i => registry.GetPreferredKey(i), StringComparer.OrdinalIgnoreCase))
            widgets.Add(BuildWidget(registry, dataSources, info));

        var dataSourceArray = new JsonArray();
        foreach (var info in dataSources.All.OrderBy(i => dataSources.GetPreferredKey(i), StringComparer.OrdinalIgnoreCase))
            dataSourceArray.Add(BuildDataSource(dataSources, info));

        return new JsonObject
        {
            ["apiVersion"] = CurrentApiVersion,
            ["layoutApiVersion"] = LayoutManifest.CurrentApiVersion,
            ["grid"] = new JsonObject
            {
                ["defaultColumns"] = LayoutManifestConverter.DefaultColumns,
                ["defaultRows"] = LayoutManifestConverter.DefaultRows,
                ["note"] = "column/row are 0-based cell indexes; width/height are in cells. Omit column and row for auto placement. A missing min/max size means no limit.",
            },
            ["widgets"] = widgets,
            ["dataSources"] = dataSourceArray,
        };
    }

    /// <summary>카탈로그를 YAML(권장, 토큰이 적음) 또는 JSON 으로 쓴다.</summary>
    public static string Write(WidgetTypeRegistry registry, DataSourceTypeRegistry? dataSources, LayoutManifestFormat format)
        => LayoutManifestSerializer.WriteNode(Build(registry, dataSources), format,
            format == LayoutManifestFormat.Yaml
                ? "Corathing widget catalog (corathing.catalog/v1). Use these types and optionsSchema when writing a corathing.layout/v1 manifest."
                : null);

    public static string ToJson(WidgetTypeRegistry registry, DataSourceTypeRegistry? dataSources = null)
        => Write(registry, dataSources, LayoutManifestFormat.Json);

    private static JsonObject BuildWidget(WidgetTypeRegistry registry, DataSourceTypeRegistry dataSources, ICoraWidgetInfo info)
    {
        var widget = new JsonObject
        {
            ["type"] = registry.GetPreferredKey(info),
            ["fullTypeName"] = info.WidgetContextType.FullName,
            ["package"] = info.CoraPackageInfo?.Name ?? info.WidgetContextType.Assembly.GetName().Name,
            ["name"] = info.Name,
            ["description"] = info.Description,
            ["defaultTitle"] = info.DefaultTitle,
            ["localizedNames"] = Localized(info.LocalizedNames),
            ["localizedDescriptions"] = Localized(info.LocalizedDescriptions),
            ["showTitleByDefault"] = info.DefaultVisibleTitle,
            // 0 이하는 "제한 없음" 이라 생략 (최소는 1 로 간주)
            ["size"] = new JsonObject
            {
                ["defaultWidth"] = info.DefaultColumnSpan,
                ["defaultHeight"] = info.DefaultRowSpan,
                ["minWidth"] = Positive(info.MinimumColumnSpan),
                ["minHeight"] = Positive(info.MinimumRowSpan),
                ["maxWidth"] = Positive(info.MaximumColumnSpan),
                ["maxHeight"] = Positive(info.MaximumRowSpan),
            },
        };

        var settingsType = info.WidgetCustomSettingsType;
        if (settingsType != null)
        {
            widget["optionsSchema"] = OptionsSchema(settingsType);
            widget["defaultOptions"] = DefaultOptions(settingsType);

            var references = new JsonArray();
            foreach (var (property, attribute) in LayoutManifestConverter.DataSourceReferenceProperties(settingsType))
            {
                var accepted = new JsonArray();
                foreach (var candidate in dataSources.All.Where(d => attribute.DataSourceType?.IsAssignableFrom(d.DataSourceType) ?? true))
                    accepted.Add(dataSources.GetPreferredKey(candidate));
                references.Add(new JsonObject
                {
                    ["option"] = JsonNamingPolicy.CamelCase.ConvertName(property.Name),
                    ["dataSourceTypes"] = accepted,
                    ["note"] = "write \"@key\" of a data source declared under dataSources, an existing data source id, or omit to use the first one of that type.",
                });
            }
            if (references.Count > 0)
                widget["dataSourceReferences"] = references;
        }

        return widget;
    }

    private static JsonObject BuildDataSource(DataSourceTypeRegistry dataSources, ICoraDataSourceInfo info)
    {
        var dataSource = new JsonObject
        {
            ["type"] = dataSources.GetPreferredKey(info),
            ["fullTypeName"] = info.DataSourceType.FullName,
            ["package"] = info.CoraPackageInfo?.Name ?? info.DataSourceType.Assembly.GetName().Name,
            ["name"] = info.Name,
            ["description"] = info.Description,
            ["defaultTitle"] = info.DefaultTitle,
            ["localizedNames"] = Localized(info.LocalizedNames),
        };
        if (info.OptionType != null)
        {
            dataSource["optionsSchema"] = OptionsSchema(info.OptionType);
            dataSource["defaultOptions"] = DefaultOptions(info.OptionType);
        }
        return dataSource;
    }

    /// <summary>
    /// 옵션 타입의 JSON Schema. 데이터소스 참조 속성은 Guid 대신 "@key" 도 받는다는 걸 스키마에 반영한다.
    /// </summary>
    internal static JsonNode OptionsSchema(Type settingsType)
    {
        var schema = LayoutManifestConverter.JsonOptions.GetJsonSchemaAsNode(
            settingsType,
            new JsonSchemaExporterOptions { TreatNullObliviousAsNonNullable = false });

        if (schema is JsonObject obj && obj["properties"] is JsonObject properties)
        {
            foreach (var (property, _) in LayoutManifestConverter.DataSourceReferenceProperties(settingsType))
            {
                var name = JsonNamingPolicy.CamelCase.ConvertName(property.Name);
                if (properties.ContainsKey(name))
                    properties[name] = DataSourceReferenceSchema();
            }

            // 비밀 값: 매니페스트에 적어 넣을 수는 있지만 내보내기에는 나오지 않는다 (백서 D-29).
            foreach (var property in SecretOptions.SecretProperties(settingsType))
            {
                var name = SecretOptions.JsonName(property, LayoutManifestConverter.JsonOptions);
                if (properties[name] is JsonObject secret)
                {
                    secret["writeOnly"] = true;
                    secret["description"] = SecretDescription;
                }
            }
        }
        return schema;
    }

    internal const string SecretDescription =
        "Secret (token or password). Stored encrypted for the current Windows user and never exported. " +
        "Write it only when the user gives it; when re-importing an exported layout, leave it out to keep the saved value.";

    internal static JsonObject DataSourceReferenceSchema() => new()
    {
        ["type"] = new JsonArray("string", "null"),
        ["pattern"] = "^(@[A-Za-z][A-Za-z0-9_-]*|[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12})$",
        ["description"] = "\"@key\" of a data source declared under dataSources, or an existing data source id. Omit to use the first data source of that type.",
    };

    internal static JsonNode? DefaultOptions(Type settingsType)
    {
        try
        {
            return JsonSerializer.SerializeToNode(Activator.CreateInstance(settingsType), settingsType, LayoutManifestConverter.JsonOptions);
        }
        catch (Exception)
        {
            // 기본 생성자가 없거나 생성 중 실패하는 옵션은 기본값을 싣지 않는다.
            return null;
        }
    }

    private static JsonNode? Positive(int value) => value > 0 ? JsonValue.Create(value) : null;

    private static JsonObject? Localized(Dictionary<ApplicationLanguage, string>? values)
    {
        if (values == null || values.Count == 0)
            return null;
        var obj = new JsonObject();
        foreach (var (language, value) in values)
            obj[language.ToString()] = value;
        return obj;
    }
}
