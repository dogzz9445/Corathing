using System.Reflection;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;

using Corathing.Contracts.Attributes;
using Corathing.Contracts.Bases;
using Corathing.Contracts.Configurations;
using Corathing.Contracts.Services;

namespace Corathing.Contracts.Utils.Secrets;

/// <summary>
/// 옵션의 비밀 값(<see cref="CoraSecretAttribute"/>)을 다루는 곳. 배경: 백서 D-29.
/// <list type="bullet">
/// <item>상태 파일에 쓸 때: <see cref="Protect"/> (직렬화한 JSON 을 고친다. 메모리의 옵션은 평문 그대로).</item>
/// <item>위젯·데이터소스를 만들 때: <see cref="Unprotect"/> (옵션 객체를 고친다).</item>
/// <item>매니페스트로 내보낼 때: <see cref="Remove"/>.</item>
/// <item>매니페스트를 가져와 같은 데이터소스를 바꿀 때: <see cref="CarryOver"/>.</item>
/// </list>
/// 지원하는 속성 타입은 <c>string</c> 과 <c>Dictionary&lt;string, string&gt;</c>(값만 비밀). 다른 타입에 붙은 속성은 무시한다.
/// </summary>
public static class SecretOptions
{
    /// <summary>
    /// 감싼 값의 머리. 뒤에 감싼 방식이 붙는다 (예: "corasecret:dpapi:v1:…").
    /// </summary>
    public const string Prefix = "corasecret:";

    public static bool IsProtected(string? value)
        => value != null && value.StartsWith(Prefix, StringComparison.Ordinal);

    public static bool HasSecrets(Type? optionType)
        => optionType != null && SecretProperties(optionType).Any();

    /// <summary>
    /// 비밀 값 속성. public 인스턴스 속성 중 <see cref="CoraSecretAttribute"/> 가 붙고 타입이 지원되는 것.
    /// </summary>
    public static IEnumerable<PropertyInfo> SecretProperties(Type optionType)
    {
        foreach (var property in optionType.GetProperties(BindingFlags.Public | BindingFlags.Instance))
        {
            if (property.GetCustomAttribute<CoraSecretAttribute>() == null)
                continue;
            if (property.GetIndexParameters().Length > 0)
                continue;
            if (property.PropertyType == typeof(string) || IsStringDictionary(property.PropertyType))
                yield return property;
        }
    }

    /// <summary>
    /// 직렬화된 JSON 에서 그 속성의 이름. <see cref="JsonPropertyNameAttribute"/> 가 있으면 그것, 없으면 이름 규칙대로.
    /// </summary>
    public static string JsonName(PropertyInfo property, JsonSerializerOptions? options = null)
        => property.GetCustomAttribute<JsonPropertyNameAttribute>()?.Name
           ?? options?.PropertyNamingPolicy?.ConvertName(property.Name)
           ?? property.Name;

    /// <summary>
    /// 상태 파일에 쓸 JSON(기본 직렬화, PascalCase)의 비밀 값을 감싼다. 이미 감싼 값과 빈 값은 그대로 둔다.
    /// </summary>
    /// <param name="option">옵션 객체를 직렬화한 노드. JSON 객체가 아니면 아무것도 하지 않는다.</param>
    /// <param name="optionType">옵션 타입 (비밀 값 속성을 찾는 데 씀).</param>
    /// <param name="options">그 JSON 을 쓴 직렬화 옵션. null 이면 기본(속성 이름 그대로).</param>
    public static void Protect(JsonNode? option, Type optionType, ISecretService secrets, JsonSerializerOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(optionType);
        ArgumentNullException.ThrowIfNull(secrets);
        if (option is not JsonObject obj)
            return;

        foreach (var property in SecretProperties(optionType))
        {
            if (!TryGetProperty(obj, JsonName(property, options), options, out var name, out var node))
                continue;

            if (property.PropertyType == typeof(string))
            {
                if (TryGetString(node, out var value) && ShouldProtect(value))
                    obj[name] = secrets.Protect(value);
            }
            else if (node is JsonObject map)
            {
                foreach (var key in map.Select(pair => pair.Key).ToList())
                {
                    if (TryGetString(map[key], out var value) && ShouldProtect(value))
                        map[key] = secrets.Protect(value);
                }
            }
        }
    }

    /// <summary>
    /// 상태 파일의 "Dashboards" 노드(<see cref="AppDashboardState"/> 를 기본 직렬화한 것)에서
    /// 모든 데이터소스·위젯 옵션의 비밀 값을 감싼다. 옵션 타입을 모르는(패키지가 안 읽힌) 항목은 그대로 둔다.
    /// </summary>
    /// <param name="dataSourceOptionType">데이터소스 타입 이름 → 옵션 타입.</param>
    /// <param name="widgetOptionType">위젯 타입 이름 → 옵션 타입.</param>
    public static void ProtectDashboard(
        JsonNode? dashboards,
        Func<string?, Type?> dataSourceOptionType,
        Func<string?, Type?> widgetOptionType,
        ISecretService secrets)
    {
        ArgumentNullException.ThrowIfNull(secrets);
        if (dashboards is not JsonObject root)
            return;

        ProtectEntries(root[nameof(AppDashboardState.DataSources)], nameof(DataSourceState.CustomSettigns), dataSourceOptionType, secrets);
        ProtectEntries(root[nameof(AppDashboardState.Widgets)], nameof(WidgetState.CustomSettings), widgetOptionType, secrets);
    }

    private static void ProtectEntries(JsonNode? entries, string settingsName, Func<string?, Type?> optionType, ISecretService secrets)
    {
        if (entries is not JsonArray array)
            return;
        foreach (var entry in array.OfType<JsonObject>())
        {
            if (entry[settingsName] is not JsonObject settings)
                continue;
            string? typeName = null;
            if (entry[nameof(DataSourceState.CoreSettings)] is JsonObject core && TryGetString(core[nameof(DataSourceCoreState.TypeName)], out var name))
                typeName = name;
            var type = optionType(typeName);
            if (type != null)
                Protect(settings, type, secrets);
        }
    }

    /// <summary>
    /// 옵션 객체의 감싼 비밀 값을 푼다. 감싸지 않은 값(예전 평문)은 그대로.
    /// 풀 수 없는 값은 비운다 (글자는 null, 사전은 그 항목을 뺀다) — 다시 입력해야 한다.
    /// </summary>
    /// <returns>풀지 못해 비운 값의 수.</returns>
    public static int Unprotect(object? option, ISecretService secrets)
    {
        ArgumentNullException.ThrowIfNull(secrets);
        if (option == null)
            return 0;

        int failed = 0;
        foreach (var property in SecretProperties(option.GetType()))
        {
            // 글자는 속성을 바꾸고, 사전은 그 안의 값을 바꾼다.
            if (!property.CanRead || (property.PropertyType == typeof(string) && !property.CanWrite))
                continue;

            if (property.PropertyType == typeof(string))
            {
                var value = (string?)property.GetValue(option);
                if (!IsProtected(value))
                    continue;
                var plain = secrets.Unprotect(value!);
                if (plain == null)
                    failed++;
                property.SetValue(option, plain);
            }
            else if (property.GetValue(option) is IDictionary<string, string> map)
            {
                foreach (var key in map.Keys.ToList())
                {
                    var value = map[key];
                    if (!IsProtected(value))
                        continue;
                    var plain = secrets.Unprotect(value);
                    if (plain == null)
                    {
                        failed++;
                        map.Remove(key);
                    }
                    else
                    {
                        map[key] = plain;
                    }
                }
            }
        }
        return failed;
    }

    /// <summary>
    /// 내보낼 JSON 에서 비밀 값 속성을 뺀다.
    /// </summary>
    /// <param name="options">그 JSON 을 쓴 직렬화 옵션 (매니페스트는 camelCase).</param>
    /// <returns>뺀 속성의 JSON 이름.</returns>
    public static List<string> Remove(JsonObject? option, Type optionType, JsonSerializerOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(optionType);
        var removed = new List<string>();
        if (option == null)
            return removed;

        foreach (var property in SecretProperties(optionType))
        {
            if (TryGetProperty(option, JsonName(property, options), options, out var name, out _))
            {
                option.Remove(name);
                removed.Add(name);
            }
        }
        return removed;
    }

    /// <summary>
    /// 새 옵션에 비어 있는(null) 비밀 값을 이전 옵션에서 가져온다. 매니페스트로 내보냈다가 다시 가져올 때 토큰을 잃지 않게.
    /// 이전 값이 감싼 글자면 감싼 채로 옮긴다 (위젯·데이터소스를 만들 때 <see cref="Unprotect"/> 가 푼다).
    /// </summary>
    /// <param name="previous">이전 옵션. 옵션 객체이거나 상태 파일에서 읽은 <see cref="JsonElement"/>(기본 직렬화).</param>
    /// <param name="next">새 옵션 객체.</param>
    /// <returns>가져온 속성의 이름.</returns>
    public static List<string> CarryOver(object? previous, object? next)
    {
        var carried = new List<string>();
        if (previous == null || next == null)
            return carried;

        foreach (var property in SecretProperties(next.GetType()))
        {
            if (!property.CanRead || !property.CanWrite || property.GetValue(next) != null)
                continue;

            object? value = null;
            if (previous is JsonElement element)
            {
                if (element.ValueKind == JsonValueKind.Object
                    && element.TryGetProperty(JsonName(property), out var saved)
                    && saved.ValueKind != JsonValueKind.Null)
                {
                    try
                    {
                        value = saved.Deserialize(property.PropertyType);
                    }
                    catch (JsonException)
                    {
                        value = null;
                    }
                }
            }
            else if (previous.GetType() == next.GetType())
            {
                value = property.GetValue(previous);
                if (value is IDictionary<string, string> map)
                    value = CopyDictionary(map, property.PropertyType);
            }

            if (value == null || value is string { Length: 0 } || value is IDictionary<string, string> { Count: 0 })
                continue;

            property.SetValue(next, value);
            carried.Add(property.Name);
        }
        return carried;
    }

    private static bool ShouldProtect(string? value)
        => !string.IsNullOrEmpty(value) && !IsProtected(value);

    private static bool TryGetString(JsonNode? node, out string value)
    {
        value = "";
        if (node is JsonValue jsonValue && jsonValue.GetValueKind() == JsonValueKind.String)
        {
            value = jsonValue.GetValue<string>();
            return true;
        }
        return false;
    }

    private static bool TryGetProperty(JsonObject obj, string name, JsonSerializerOptions? options, out string actualName, out JsonNode? node)
    {
        if (obj.TryGetPropertyValue(name, out node))
        {
            actualName = name;
            return true;
        }
        if (options?.PropertyNameCaseInsensitive == true)
        {
            foreach (var pair in obj)
            {
                if (string.Equals(pair.Key, name, StringComparison.OrdinalIgnoreCase))
                {
                    actualName = pair.Key;
                    node = pair.Value;
                    return true;
                }
            }
        }
        actualName = name;
        node = null;
        return false;
    }

    private static bool IsStringDictionary(Type type)
        => typeof(IDictionary<string, string>).IsAssignableFrom(type)
           && (type.IsInterface || type.GetConstructor(Type.EmptyTypes) != null);

    private static object CopyDictionary(IDictionary<string, string> source, Type targetType)
    {
        IDictionary<string, string> copy = targetType.IsInterface
            ? new Dictionary<string, string>()
            : (IDictionary<string, string>)Activator.CreateInstance(targetType)!;
        foreach (var pair in source)
            copy[pair.Key] = pair.Value;
        return copy;
    }
}
