using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;

using YamlDotNet.Core;
using YamlDotNet.RepresentationModel;
using YamlDotNet.Serialization;

namespace Corathing.Contracts.Utils.Manifests;

public enum LayoutManifestFormat
{
    Json,
    Yaml,
}

/// <summary>
/// 매니페스트 읽기/쓰기. YAML 은 JSON 데이터 모델로 변환해서 같은 규칙(<see cref="LayoutManifestConverter.JsonOptions"/>)으로 처리하므로
/// 두 포맷의 의미가 완전히 같다. (YAML = 사람/AI 작성용, JSON = 도구/스키마 검증용)
/// </summary>
public static class LayoutManifestSerializer
{
    public static LayoutManifestFormat DetectFormat(string? path, string content)
    {
        var extension = Path.GetExtension(path ?? "").ToLowerInvariant();
        if (extension is ".yaml" or ".yml")
            return LayoutManifestFormat.Yaml;
        if (extension == ".json")
            return LayoutManifestFormat.Json;
        return content.TrimStart().StartsWith('{') ? LayoutManifestFormat.Json : LayoutManifestFormat.Yaml;
    }

    /// <summary>
    /// 문자열을 매니페스트로 읽는다. 문법/구조 오류는 예외 대신 diagnostics 로 돌려준다 (실패 시 null).
    /// </summary>
    public static LayoutManifest? Read(string content, LayoutManifestFormat format, List<LayoutDiagnostic> diagnostics)
    {
        ArgumentNullException.ThrowIfNull(content);
        ArgumentNullException.ThrowIfNull(diagnostics);

        JsonNode? node;
        try
        {
            node = format == LayoutManifestFormat.Yaml ? YamlToJson(content) : JsonNode.Parse(content);
        }
        catch (YamlException e)
        {
            diagnostics.Add(new(LayoutDiagnosticSeverity.Error, $"line {e.Start.Line}", $"YAML syntax error: {e.Message}"));
            return null;
        }
        catch (JsonException e)
        {
            diagnostics.Add(new(LayoutDiagnosticSeverity.Error, $"line {(e.LineNumber ?? 0) + 1}", $"JSON syntax error: {e.Message}"));
            return null;
        }

        if (node is not JsonObject)
        {
            diagnostics.Add(new(LayoutDiagnosticSeverity.Error, "$", "manifest root must be an object with 'apiVersion' and 'projects'."));
            return null;
        }

        try
        {
            return node.Deserialize<LayoutManifest>(LayoutManifestConverter.JsonOptions);
        }
        catch (JsonException e)
        {
            var path = string.IsNullOrEmpty(e.Path) ? "$" : e.Path.TrimStart('$', '.');
            diagnostics.Add(new(LayoutDiagnosticSeverity.Error, path, e.Message.Split(" Path:")[0]));
            return null;
        }
    }

    public static string Write(LayoutManifest manifest, LayoutManifestFormat format)
    {
        ArgumentNullException.ThrowIfNull(manifest);

        var node = JsonSerializer.SerializeToNode(manifest, LayoutManifestConverter.JsonOptions)!;
        if (format == LayoutManifestFormat.Json)
            return node.ToJsonString(LayoutManifestConverter.JsonOptions);

        var serializer = new SerializerBuilder()
            .WithQuotingNecessaryStrings()
            .DisableAliases()
            .Build();
        return serializer.Serialize(JsonToPlain(node));
    }

    #region YAML <-> JSON

    private static JsonNode? YamlToJson(string yaml)
    {
        var stream = new YamlStream();
        using (var reader = new StringReader(yaml))
            stream.Load(reader);

        if (stream.Documents.Count == 0)
            return null;
        return Convert(stream.Documents[0].RootNode);
    }

    private static JsonNode? Convert(YamlNode node)
    {
        switch (node)
        {
            case YamlMappingNode mapping:
                var obj = new JsonObject();
                foreach (var (key, value) in mapping.Children)
                {
                    var name = ((YamlScalarNode)key).Value ?? "";
                    obj[name] = Convert(value);
                }
                return obj;

            case YamlSequenceNode sequence:
                var array = new JsonArray();
                foreach (var item in sequence.Children)
                    array.Add(Convert(item));
                return array;

            case YamlScalarNode scalar:
                return ConvertScalar(scalar);

            default:
                throw new YamlException(node.Start, node.End, $"unsupported YAML node '{node.NodeType}'.");
        }
    }

    /// <summary>
    /// 따옴표 없는 스칼라만 YAML 1.2 core 규칙으로 null/bool/숫자 추론. 따옴표가 있으면 항상 문자열.
    /// </summary>
    private static JsonNode? ConvertScalar(YamlScalarNode scalar)
    {
        var value = scalar.Value ?? "";
        if (scalar.Style != ScalarStyle.Plain)
            return JsonValue.Create(value);

        switch (value)
        {
            case "" or "~" or "null" or "Null" or "NULL":
                return null;
            case "true" or "True" or "TRUE":
                return JsonValue.Create(true);
            case "false" or "False" or "FALSE":
                return JsonValue.Create(false);
        }

        if (long.TryParse(value, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var l))
            return JsonValue.Create(l);
        if (double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var d)
            && value.IndexOfAny(new[] { '.', 'e', 'E' }) >= 0)
            return JsonValue.Create(d);

        return JsonValue.Create(value);
    }

    private static object? JsonToPlain(JsonNode? node)
        => node switch
        {
            null => null,
            JsonObject obj => obj.ToDictionary(p => p.Key, p => JsonToPlain(p.Value)),
            JsonArray arr => arr.Select(JsonToPlain).ToList(),
            JsonValue value => value.GetValueKind() switch
            {
                JsonValueKind.String => value.GetValue<string>(),
                JsonValueKind.True => true,
                JsonValueKind.False => false,
                JsonValueKind.Number => value.TryGetValue<long>(out var l) ? l : value.GetValue<double>(),
                _ => null,
            },
            _ => null,
        };

    #endregion
}
