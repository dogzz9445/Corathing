using Corathing.Contracts.Entries;

namespace Corathing.Contracts.Utils.Manifests;

/// <summary>
/// 매니페스트의 위젯 타입 문자열 ↔ <see cref="ICoraWidgetInfo"/> 해석기.
///
/// 짧은 키 규칙: 위젯 컨텍스트 클래스 이름에서 접미사(WidgetContext, WidgetViewModel, Context, ViewModel)를 뗀 것.
///   OpenerWidgetContext → "Opener", NoteWidgetViewModel → "Note", ToDoListWidgetContext → "ToDoList"
/// 대소문자는 구분하지 않으며, 전체 타입 이름도 항상 받아들인다.
/// 서로 다른 패키지에서 짧은 키가 겹치면 그 키는 모호하므로 전체 이름을 써야 한다.
/// </summary>
public sealed class WidgetTypeRegistry
{
    private static readonly string[] Suffixes = { "WidgetContext", "WidgetViewModel", "Context", "ViewModel" };

    private readonly Dictionary<string, ICoraWidgetInfo> _byFullName = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, List<ICoraWidgetInfo>> _byKey = new(StringComparer.OrdinalIgnoreCase);

    public WidgetTypeRegistry(IEnumerable<ICoraWidgetInfo> widgetInfos)
    {
        foreach (var info in widgetInfos)
        {
            if (info?.WidgetContextType?.FullName is not string fullName)
                continue;

            _byFullName[fullName] = info;

            var key = GetShortKey(info.WidgetContextType);
            if (!_byKey.TryGetValue(key, out var list))
                _byKey[key] = list = new List<ICoraWidgetInfo>();
            list.Add(info);
        }
    }

    public IEnumerable<ICoraWidgetInfo> All => _byFullName.Values;

    public static string GetShortKey(Type contextType)
    {
        var name = contextType.Name;
        foreach (var suffix in Suffixes)
        {
            if (name.Length > suffix.Length && name.EndsWith(suffix, StringComparison.Ordinal))
                return name[..^suffix.Length];
        }
        return name;
    }

    /// <summary>export 용: 모호하지 않으면 짧은 키, 아니면 전체 이름.</summary>
    public string GetPreferredKey(ICoraWidgetInfo info)
    {
        var key = GetShortKey(info.WidgetContextType);
        return _byKey.TryGetValue(key, out var list) && list.Count == 1
            ? key
            : info.WidgetContextType.FullName!;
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

    public bool TryResolve(string? type, out ICoraWidgetInfo? info, out string? error)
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
            error = $"type '{type}' is ambiguous. Use one of: {string.Join(", ", list.Select(i => i.WidgetContextType.FullName))}";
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
        error = $"unknown widget type '{type}'."
            + (suggestion != null ? $" Did you mean '{suggestion}'?" : "")
            + $" Known types: {string.Join(", ", known)}";
        return false;
    }
}
