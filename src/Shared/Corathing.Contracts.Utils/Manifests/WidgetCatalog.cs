using System.Reflection;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Schema;

using Corathing.Contracts.Attributes;
using Corathing.Contracts.Entries;
using Corathing.Contracts.Services;

namespace Corathing.Contracts.Utils.Manifests;

/// <summary>
/// 현재 로드된 위젯들의 "카탈로그" 를 만든다. AI/스킬이 매니페스트를 작성할 때 참고하는 계약서:
/// - type        : 매니페스트에 쓸 키
/// - 이름/설명   : 언어별
/// - 크기        : 기본/최소/최대 (칸)
/// - optionsSchema : 옵션 JSON Schema (매니페스트와 같은 camelCase/enum 문자열 규칙)
/// - dataSourceReferences : 데이터소스 Id 를 받는 옵션 속성 (v1 에서는 Guid 를 그대로 쓰거나 생략)
/// 위젯 패키지가 추가되면 카탈로그도 자동으로 늘어나므로, 스킬은 고정된 위젯 목록을 들고 있을 필요가 없다.
/// </summary>
public static class WidgetCatalog
{
    public const string CurrentApiVersion = "corathing.catalog/v1";

    public static JsonObject Build(WidgetTypeRegistry registry)
    {
        ArgumentNullException.ThrowIfNull(registry);

        var widgets = new JsonArray();
        foreach (var info in registry.All.OrderBy(i => registry.GetPreferredKey(i), StringComparer.OrdinalIgnoreCase))
        {
            widgets.Add(BuildWidget(registry, info));
        }

        return new JsonObject
        {
            ["apiVersion"] = CurrentApiVersion,
            ["layoutApiVersion"] = LayoutManifest.CurrentApiVersion,
            ["grid"] = new JsonObject
            {
                ["defaultColumns"] = LayoutManifestConverter.DefaultColumns,
                ["defaultRows"] = LayoutManifestConverter.DefaultRows,
                ["note"] = "column/row are 0-based cell indexes; width/height are in cells. Omit column and row for auto placement.",
            },
            ["widgets"] = widgets,
        };
    }

    public static string ToJson(WidgetTypeRegistry registry)
        => Build(registry).ToJsonString(new JsonSerializerOptions { WriteIndented = true });

    private static JsonObject BuildWidget(WidgetTypeRegistry registry, ICoraWidgetInfo info)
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
            ["size"] = new JsonObject
            {
                ["defaultWidth"] = info.DefaultColumnSpan,
                ["defaultHeight"] = info.DefaultRowSpan,
                ["minWidth"] = info.MinimumColumnSpan,
                ["minHeight"] = info.MinimumRowSpan,
                ["maxWidth"] = info.MaximumColumnSpan,
                ["maxHeight"] = info.MaximumRowSpan,
            },
        };

        var settingsType = info.WidgetCustomSettingsType;
        if (settingsType != null)
        {
            widget["optionsSchema"] = LayoutManifestConverter.JsonOptions.GetJsonSchemaAsNode(
                settingsType,
                new JsonSchemaExporterOptions { TreatNullObliviousAsNonNullable = false });

            try
            {
                widget["defaultOptions"] = JsonSerializer.SerializeToNode(
                    Activator.CreateInstance(settingsType), settingsType, LayoutManifestConverter.JsonOptions);
            }
            catch (Exception)
            {
                // 기본 생성자가 없거나 생성 중 실패하는 옵션은 기본값을 싣지 않는다.
            }

            var references = new JsonArray();
            foreach (var property in settingsType.GetProperties(BindingFlags.Public | BindingFlags.Instance))
            {
                var attribute = property.GetCustomAttribute<ReferenceCoraDataSourcePropertyAttribute>();
                if (attribute == null)
                    continue;
                references.Add(new JsonObject
                {
                    ["option"] = JsonNamingPolicy.CamelCase.ConvertName(property.Name),
                    ["dataSourceType"] = attribute.DataSourceType.FullName,
                });
            }
            if (references.Count > 0)
                widget["dataSourceReferences"] = references;
        }

        return widget;
    }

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
