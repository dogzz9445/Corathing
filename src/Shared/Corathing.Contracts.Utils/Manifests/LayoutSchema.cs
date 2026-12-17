using System.Text.Json.Nodes;

using Corathing.Contracts.Entries;

namespace Corathing.Contracts.Utils.Manifests;

/// <summary>
/// 레이아웃 매니페스트 자체의 JSON Schema (draft 2020-12). 로드된 위젯/데이터소스 타입과 각 옵션 스키마를 합성한다.
///
/// YAML 을 쓰는 가장 큰 이득을 살리기 위한 것: VS Code 의 YAML 확장(yaml-language-server)에서
///   # yaml-language-server: $schema=./corathing-layout.schema.json
/// 한 줄이면 위젯 타입/옵션 자동완성과 실시간 검증이 된다. AI 도 작성 전에 읽고 형태를 맞출 수 있다.
/// 스키마는 형태만 검사한다. 겹침/칸 범위/"@key" 존재 여부 같은 의미 검사는 --validate-layout 이 한다.
/// </summary>
public static class LayoutSchema
{
    public const string SchemaFileName = "corathing-layout.schema.json";

    public static JsonObject Build(WidgetTypeRegistry widgets, DataSourceTypeRegistry? dataSources = null)
    {
        ArgumentNullException.ThrowIfNull(widgets);
        dataSources ??= DataSourceTypeRegistry.Empty;

        return new JsonObject
        {
            ["$schema"] = "https://json-schema.org/draft/2020-12/schema",
            ["title"] = $"Corathing layout manifest ({LayoutManifest.CurrentApiVersion})",
            ["type"] = "object",
            ["additionalProperties"] = false,
            ["required"] = new JsonArray("projects"),
            ["properties"] = new JsonObject
            {
                ["apiVersion"] = new JsonObject { ["const"] = LayoutManifest.CurrentApiVersion },
                ["template"] = Ref("template"),
                ["dataSources"] = Array(Ref("dataSource"), "Shared data sources (to-do lists, web sessions, ...). Widgets refer to them with \"@key\"."),
                ["projects"] = Array(Ref("project"), "Projects shown as top-level tabs."),
            },
            ["$defs"] = new JsonObject
            {
                ["id"] = new JsonObject
                {
                    ["type"] = "string",
                    ["pattern"] = "^[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}$",
                    ["description"] = "Keep an existing item. Omit for new items.",
                },
                ["project"] = Object(new JsonObject
                {
                    ["id"] = Ref("id"),
                    ["name"] = Text("Project name."),
                    ["selectedWorkflow"] = Text("Name of the workflow opened first. Defaults to the first one."),
                    ["workflows"] = Array(Ref("workflow"), "Workflows shown as tabs inside the project."),
                }, "name"),
                ["workflow"] = Object(new JsonObject
                {
                    ["id"] = Ref("id"),
                    ["name"] = Text("Workflow name."),
                    ["columns"] = Integer(1, 64, $"Grid width in cells (default {LayoutManifestConverter.DefaultColumns})."),
                    ["rows"] = Integer(1, null, $"Visible grid height in cells (default {LayoutManifestConverter.DefaultRows}). Widgets below scroll."),
                    ["widgets"] = Array(Ref("widget"), "Widgets in this workflow. Without column/row they are auto-placed in order."),
                }, "name"),
                ["widget"] = Widget(widgets),
                ["dataSource"] = DataSource(dataSources),
                ["template"] = Template(),
                ["translation"] = Object(new JsonObject
                {
                    ["name"] = Text(null),
                    ["description"] = Text(null),
                    ["category"] = Text(null),
                    ["text"] = new JsonObject
                    {
                        ["type"] = "object",
                        ["additionalProperties"] = new JsonObject { ["type"] = "string" },
                        ["description"] = "Original text -> translated text. Only names, titles and option texts that equal the original exactly change.",
                    },
                }),
            },
        };
    }

    public static string ToJson(WidgetTypeRegistry widgets, DataSourceTypeRegistry? dataSources = null)
        => LayoutManifestSerializer.WriteNode(Build(widgets, dataSources), LayoutManifestFormat.Json, null);

    private static JsonObject Widget(WidgetTypeRegistry registry)
    {
        var schema = Object(new JsonObject
        {
            ["id"] = Ref("id"),
            ["type"] = TypeKey(registry.All.Select(registry.GetPreferredKey), "Widget type from the catalog."),
            ["title"] = Text("Title. Defaults to the widget's default title."),
            ["showTitle"] = new JsonObject { ["type"] = "boolean" },
            ["column"] = Integer(0, null, "0-based left cell. Set together with row, or omit both for auto placement."),
            ["row"] = Integer(0, null, "0-based top cell. Set together with column, or omit both for auto placement."),
            ["width"] = Integer(1, null, "Width in cells. Defaults to the widget's default size."),
            ["height"] = Integer(1, null, "Height in cells. Defaults to the widget's default size."),
            ["background"] = new JsonObject
            {
                ["type"] = "string",
                ["pattern"] = "^#([0-9a-fA-F]{6}|[0-9a-fA-F]{8})$",
                ["description"] = "#RRGGBB or #AARRGGBB. Omit to use the theme background.",
            },
            ["tags"] = Text(null),
            ["options"] = new JsonObject { ["type"] = "object", ["description"] = "Widget options; shape depends on type (see the catalog)." },
            ["requires"] = Array(Text(null), "Templates only: things this PC must have, e.g. \"app:vscode\", \"serial:first\". If one is missing the widget is left out."),
        }, "type");

        schema["allOf"] = TypedOptions(registry.All.Select(i => (Keys: TypeKeys(registry.GetPreferredKey(i), i.WidgetContextType), i.WidgetCustomSettingsType)));
        return schema;
    }

    private static JsonObject Template()
        => Object(new JsonObject
        {
            ["id"] = new JsonObject { ["type"] = "string", ["pattern"] = "^[a-z0-9][a-z0-9-]*$", ["description"] = "Template id. A user template with the same id replaces the bundled one." },
            ["name"] = Text("Name shown in the gallery (English)."),
            ["description"] = Text("One or two sentences shown in the gallery."),
            ["category"] = Text("Gallery group, e.g. Everyday, Work, Devices."),
            ["order"] = new JsonObject { ["type"] = "integer", ["description"] = "Gallery order (smaller first)." },
            ["translations"] = new JsonObject
            {
                ["type"] = "object",
                ["additionalProperties"] = Ref("translation"),
                ["description"] = "Per language (\"ko\" or \"ko-KR\"): name, description and a text table.",
            },
        });

    private static JsonObject DataSource(DataSourceTypeRegistry registry)
    {
        var schema = Object(new JsonObject
        {
            ["key"] = new JsonObject
            {
                ["type"] = "string",
                ["pattern"] = "^[A-Za-z][A-Za-z0-9_-]*$",
                ["description"] = "Name used in widget options as \"@key\".",
            },
            ["id"] = Ref("id"),
            ["type"] = TypeKey(registry.All.Select(registry.GetPreferredKey), "Data source type from the catalog."),
            ["title"] = Text("Display name. Defaults to the data source's default title."),
            ["options"] = new JsonObject { ["type"] = "object", ["description"] = "Data source options; shape depends on type (see the catalog)." },
        }, "key", "type");

        schema["allOf"] = TypedOptions(registry.All.Select(i => (Keys: TypeKeys(registry.GetPreferredKey(i), i.DataSourceType), i.OptionType)));
        return schema;
    }

    private static string[] TypeKeys(string preferred, Type type)
        => preferred == type.FullName ? new[] { preferred } : new[] { preferred, type.FullName! };

    /// <summary>type 값에 따라 options 스키마를 고르는 if/then 목록.</summary>
    private static JsonArray TypedOptions(IEnumerable<(string[] Keys, Type? OptionsType)> types)
    {
        var allOf = new JsonArray();
        foreach (var (keys, optionsType) in types)
        {
            var enumValues = new JsonArray();
            foreach (var key in keys)
                enumValues.Add(key);

            allOf.Add(new JsonObject
            {
                ["if"] = new JsonObject
                {
                    ["required"] = new JsonArray("type"),
                    ["properties"] = new JsonObject { ["type"] = new JsonObject { ["enum"] = enumValues } },
                },
                ["then"] = new JsonObject
                {
                    ["properties"] = new JsonObject
                    {
                        ["options"] = optionsType != null
                            ? WidgetCatalog.OptionsSchema(optionsType)
                            : new JsonObject { ["type"] = "object", ["maxProperties"] = 0, ["description"] = "This type has no options." },
                    },
                },
            });
        }
        return allOf;
    }

    private static JsonObject TypeKey(IEnumerable<string> keys, string description)
    {
        var enumValues = new JsonArray();
        foreach (var key in keys.OrderBy(k => k, StringComparer.OrdinalIgnoreCase))
            enumValues.Add(key);
        return new JsonObject
        {
            ["description"] = description + " Full .NET type names are also accepted.",
            ["anyOf"] = new JsonArray(
                new JsonObject { ["enum"] = enumValues },
                new JsonObject { ["type"] = "string", ["pattern"] = "^[A-Za-z_][A-Za-z0-9_]*(\\.[A-Za-z_][A-Za-z0-9_]*)+$" }),
        };
    }

    private static JsonObject Object(JsonObject properties, params string[] required)
    {
        var obj = new JsonObject { ["type"] = "object", ["additionalProperties"] = false, ["properties"] = properties };
        if (required.Length > 0)
        {
            var array = new JsonArray();
            foreach (var name in required)
                array.Add(name);
            obj["required"] = array;
        }
        return obj;
    }

    private static JsonObject Array(JsonNode items, string description)
        => new() { ["type"] = "array", ["items"] = items, ["description"] = description };

    private static JsonObject Ref(string name) => new() { ["$ref"] = $"#/$defs/{name}" };

    private static JsonObject Text(string? description)
    {
        var obj = new JsonObject { ["type"] = "string" };
        if (description != null)
            obj["description"] = description;
        return obj;
    }

    private static JsonObject Integer(int? minimum, int? maximum, string description)
    {
        var obj = new JsonObject { ["type"] = "integer", ["description"] = description };
        if (minimum != null)
            obj["minimum"] = minimum;
        if (maximum != null)
            obj["maximum"] = maximum;
        return obj;
    }
}
