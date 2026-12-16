using Corathing.Contracts.Entries;

namespace Corathing.Contracts.Utils.Manifests;

/// <summary>
/// 매니페스트의 타입 문자열 ↔ 플러그인 정보 해석기 (위젯/데이터소스 공통).
///
/// 짧은 키 규칙: 컨텍스트 클래스 이름에서 접미사를 뗀 것.
///   OpenerWidgetContext → "Opener", ToDoListWidgetContext → "ToDoList", ToDoDataSourceContext → "ToDo"
/// 대소문자는 구분하지 않으며, 전체 타입 이름도 항상 받아들인다.
/// 서로 다른 패키지에서 짧은 키가 겹치면 그 키는 모호하므로 전체 이름을 써야 한다.
/// </summary>
public abstract class TypeKeyRegistry<TInfo> where TInfo : class
{
    private readonly string[] _suffixes;
    private readonly string _noun;
    private readonly Func<TInfo, Type?> _typeOf;
    private readonly Dictionary<string, TInfo> _byFullName = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, List<TInfo>> _byKey = new(StringComparer.OrdinalIgnoreCase);

    protected TypeKeyRegistry(IEnumerable<TInfo> infos, Func<TInfo, Type?> typeOf, string noun, params string[] suffixes)
    {
        _typeOf = typeOf;
        _noun = noun;
        _suffixes = suffixes;

        foreach (var info in infos ?? Enumerable.Empty<TInfo>())
        {
            if (info == null || typeOf(info)?.FullName is not string fullName)
                continue;

            _byFullName[fullName] = info;

            var key = StripSuffix(typeOf(info)!.Name, _suffixes);
            if (!_byKey.TryGetValue(key, out var list))
                _byKey[key] = list = new List<TInfo>();
            list.Add(info);
        }
    }

    public IEnumerable<TInfo> All => _byFullName.Values;

    public int Count => _byFullName.Count;

    protected static string StripSuffix(string name, string[] suffixes)
    {
        foreach (var suffix in suffixes)
        {
            if (name.Length > suffix.Length && name.EndsWith(suffix, StringComparison.Ordinal))
                return name[..^suffix.Length];
        }
        return name;
    }

    /// <summary>export 용: 모호하지 않으면 짧은 키, 아니면 전체 이름.</summary>
    public string GetPreferredKey(TInfo info)
    {
        var type = _typeOf(info)!;
        var key = StripSuffix(type.Name, _suffixes);
        return _byKey.TryGetValue(key, out var list) && list.Count == 1 ? key : type.FullName!;
    }

    public bool TryResolve(string? type, out TInfo? info, out string? error)
    {
        info = null;
        error = null;

        if (string.IsNullOrWhiteSpace(type))
        {
            error = "type is required.";
            return false;
        }

        if (_byFullName.TryGetValue(type, out info))
            return true;

        if (_byKey.TryGetValue(type, out var list))
        {
            if (list.Count == 1)
            {
                info = list[0];
                return true;
            }
            error = $"type '{type}' is ambiguous. Use one of: {string.Join(", ", list.Select(i => _typeOf(i)!.FullName))}";
            return false;
        }

        var known = _byKey.Keys.OrderBy(k => k, StringComparer.OrdinalIgnoreCase).ToList();
        // 오타 교정 제안: 부분 문자열이거나 편집 거리가 가장 가까운(길이의 1/3 이하) 키
        var suggestion = known.FirstOrDefault(k =>
                k.Contains(type, StringComparison.OrdinalIgnoreCase) || type.Contains(k, StringComparison.OrdinalIgnoreCase))
            ?? known
                .Select(k => (Key: k, Distance: EditDistance(k.ToLowerInvariant(), type.ToLowerInvariant())))
                .Where(x => x.Distance <= Math.Max(1, x.Key.Length / 3))
                .OrderBy(x => x.Distance)
                .Select(x => x.Key)
                .FirstOrDefault();
        error = $"unknown {_noun} type '{type}'."
            + (suggestion != null ? $" Did you mean '{suggestion}'?" : "")
            + $" Known types: {(known.Count == 0 ? "(none loaded)" : string.Join(", ", known))}";
        return false;
    }

    private static int EditDistance(string a, string b)
    {
        var previous = new int[b.Length + 1];
        var current = new int[b.Length + 1];
        for (int j = 0; j <= b.Length; j++)
            previous[j] = j;
        for (int i = 1; i <= a.Length; i++)
        {
            current[0] = i;
            for (int j = 1; j <= b.Length; j++)
            {
                int cost = a[i - 1] == b[j - 1] ? 0 : 1;
                current[j] = Math.Min(Math.Min(current[j - 1] + 1, previous[j] + 1), previous[j - 1] + cost);
            }
            (previous, current) = (current, previous);
        }
        return previous[b.Length];
    }
}

/// <summary>위젯 타입 키 해석기. 접미사: WidgetContext, WidgetViewModel, Context, ViewModel.</summary>
public sealed class WidgetTypeRegistry : TypeKeyRegistry<ICoraWidgetInfo>
{
    private static readonly string[] Suffixes = { "WidgetContext", "WidgetViewModel", "Context", "ViewModel" };

    public WidgetTypeRegistry(IEnumerable<ICoraWidgetInfo> widgetInfos)
        : base(widgetInfos, i => i.WidgetContextType, "widget", Suffixes)
    {
    }

    public static string GetShortKey(Type contextType) => StripSuffix(contextType.Name, Suffixes);
}

/// <summary>데이터소스 타입 키 해석기. 접미사: DataSourceContext, DataSource, Context.</summary>
public sealed class DataSourceTypeRegistry : TypeKeyRegistry<ICoraDataSourceInfo>
{
    private static readonly string[] Suffixes = { "DataSourceContext", "DataSource", "Context" };

    public static DataSourceTypeRegistry Empty { get; } = new(Array.Empty<ICoraDataSourceInfo>());

    public DataSourceTypeRegistry(IEnumerable<ICoraDataSourceInfo> dataSourceInfos)
        : base(dataSourceInfos, i => i.DataSourceType, "data source", Suffixes)
    {
    }

    public static string GetShortKey(Type dataSourceType) => StripSuffix(dataSourceType.Name, Suffixes);
}
