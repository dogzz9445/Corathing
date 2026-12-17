using System.Reflection;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;
using System.Text.RegularExpressions;

using Corathing.Contracts.Attributes;
using Corathing.Contracts.Bases;
using Corathing.Contracts.Configurations;
using Corathing.Contracts.Entries;
using Corathing.Contracts.Utils.Secrets;

namespace Corathing.Contracts.Utils.Manifests;

public enum LayoutImportMode
{
    /// <summary>기존 프로젝트/워크플로우/위젯을 모두 지우고 매니페스트 내용으로 교체 (데이터소스는 유지).</summary>
    Replace,

    /// <summary>매니페스트의 프로젝트를 추가. 같은 id 의 프로젝트가 있으면 그 프로젝트만 통째로 교체.</summary>
    Merge,
}

/// <summary>매니페스트 → 내부 상태 변환 결과. <see cref="HasErrors"/> 가 false 일 때만 적용해야 한다.</summary>
public sealed class LayoutImportResult
{
    public List<ProjectState> Projects { get; } = new();
    public List<WorkflowState> Workflows { get; } = new();
    public List<WidgetState> Widgets { get; } = new();
    public List<DataSourceState> DataSources { get; } = new();
    public List<LayoutDiagnostic> Diagnostics { get; } = new();

    /// <summary>위젯 Id → 매니페스트에 쓰인(또는 선호) 타입 키. 미리보기/요약용.</summary>
    public Dictionary<Guid, string> WidgetTypeKeys { get; } = new();

    /// <summary>자동 배치된 위젯 Id.</summary>
    public HashSet<Guid> AutoPlacedWidgets { get; } = new();

    public bool HasErrors => Diagnostics.Any(d => d.Severity == LayoutDiagnosticSeverity.Error);

    /// <summary>
    /// 변환된 상태를 대시보드 상태에 적용한다.
    /// 데이터소스는 모드와 관계없이 선언된 것만 같은 id 끼리 교체/추가하고, 선언되지 않은 기존 데이터소스는 그대로 둔다.
    /// </summary>
    public void ApplyTo(AppDashboardState dashboard, LayoutImportMode mode)
    {
        ArgumentNullException.ThrowIfNull(dashboard);
        if (HasErrors)
            throw new InvalidOperationException("Layout manifest has errors. Fix diagnostics before applying.");

        if (mode == LayoutImportMode.Replace)
        {
            dashboard.Projects.Clear();
            dashboard.Workflows.Clear();
            dashboard.Widgets.Clear();
        }
        else
        {
            var importedIds = Projects.Select(p => p.Id).ToHashSet();
            foreach (var old in dashboard.Projects.Where(p => importedIds.Contains(p.Id)).ToList())
            {
                var oldWorkflowIds = old.WorkflowIds.ToHashSet();
                var oldWidgetIds = dashboard.Workflows
                    .Where(w => oldWorkflowIds.Contains(w.Id))
                    .SelectMany(w => w.WidgetIds)
                    .ToHashSet();
                dashboard.Widgets.RemoveAll(w => oldWidgetIds.Contains(w.Id));
                dashboard.Workflows.RemoveAll(w => oldWorkflowIds.Contains(w.Id));
                dashboard.Projects.Remove(old);
            }
        }

        dashboard.Projects.AddRange(Projects);
        dashboard.Workflows.AddRange(Workflows);
        dashboard.Widgets.AddRange(Widgets);

        dashboard.DataSources ??= new List<DataSourceState>();
        var declaredIds = DataSources.Select(d => d.Id).ToHashSet();
        // 내보낸 매니페스트에는 비밀 값이 없다. 같은 데이터소스를 다시 가져올 때 매니페스트에 없는 비밀 값은 기존 것을 쓴다.
        var previous = dashboard.DataSources
            .Where(d => d != null && declaredIds.Contains(d.Id))
            .GroupBy(d => d.Id)
            .ToDictionary(g => g.Key, g => g.Last());
        foreach (var dataSource in DataSources)
        {
            if (previous.TryGetValue(dataSource.Id, out var old)
                && old.CoreSettings?.TypeName == dataSource.CoreSettings?.TypeName)
            {
                SecretOptions.CarryOver(old.CustomSettigns, dataSource.CustomSettigns);
            }
        }
        dashboard.DataSources.RemoveAll(d => d != null && declaredIds.Contains(d.Id));
        dashboard.DataSources.AddRange(DataSources);

        if (mode == LayoutImportMode.Replace || dashboard.SelectedProjectId == null
            || dashboard.Projects.All(p => p.Id != dashboard.SelectedProjectId))
        {
            dashboard.SelectedProjectId = dashboard.Projects.FirstOrDefault()?.Id;
        }

        dashboard.RefreshCache();
    }
}

/// <summary>
/// <see cref="LayoutManifest"/> ↔ <see cref="AppDashboardState"/> 변환기.
/// AI 가 고쳐서 다시 넣기 쉽도록 모든 문제를 예외 대신 <see cref="LayoutDiagnostic"/> 으로 모아서 돌려준다.
/// </summary>
public sealed class LayoutManifestConverter
{
    public const int DefaultColumns = 16;
    public const int DefaultRows = 8;
    private const int MaxAutoPlaceRows = 512;

    private static readonly Regex ColorRegex = new("^#([0-9a-fA-F]{6}|[0-9a-fA-F]{8})$", RegexOptions.Compiled);

    /// <summary>
    /// 매니페스트/옵션 직렬화 규칙: camelCase, enum 은 이름 문자열(숫자도 허용), 모르는 속성은 오류, null 은 생략.
    /// </summary>
    public static JsonSerializerOptions JsonOptions { get; } = CreateJsonOptions();

    private static readonly Regex DataSourceKeyRegex = new("^[A-Za-z][A-Za-z0-9_-]*$", RegexOptions.Compiled);

    private readonly WidgetTypeRegistry _registry;
    private readonly DataSourceTypeRegistry _dataSources;
    private readonly Func<Assembly, PackageReferenceState?> _packageReferenceProvider;

    /// <param name="registry">로드된 위젯 타입.</param>
    /// <param name="dataSources">로드된 데이터소스 타입. 생략하면 매니페스트에서 데이터소스를 선언할 수 없다.</param>
    /// <param name="packageReferenceProvider">어셈블리 → 패키지 참조 정보. 생략하면 어셈블리 이름/버전으로 만든다.</param>
    public LayoutManifestConverter(
        WidgetTypeRegistry registry,
        DataSourceTypeRegistry? dataSources = null,
        Func<Assembly, PackageReferenceState?>? packageReferenceProvider = null)
    {
        _registry = registry ?? throw new ArgumentNullException(nameof(registry));
        _dataSources = dataSources ?? DataSourceTypeRegistry.Empty;
        _packageReferenceProvider = packageReferenceProvider ?? DefaultPackageReference;
    }

    private static JsonSerializerOptions CreateJsonOptions()
    {
        var options = new JsonSerializerOptions
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            PropertyNameCaseInsensitive = true,
            UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
            DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
            WriteIndented = true,
            TypeInfoResolver = new DefaultJsonTypeInfoResolver(),
        };
        options.Converters.Add(new JsonStringEnumConverter());
        options.MakeReadOnly();
        return options;
    }

    private static PackageReferenceState DefaultPackageReference(Assembly assembly)
    {
        var name = assembly.GetName();
        return new PackageReferenceState
        {
            PackageId = null,
            PackageTitle = name.Name ?? "",
            AssemblyName = name.Name ?? "",
            AssemblyVersion = name.Version?.ToString() ?? "",
        };
    }

    #region Manifest -> State

    public LayoutImportResult ToState(LayoutManifest manifest)
    {
        ArgumentNullException.ThrowIfNull(manifest);

        var result = new LayoutImportResult();
        var usedIds = new HashSet<Guid>();

        if (manifest.ApiVersion != null && manifest.ApiVersion != LayoutManifest.CurrentApiVersion)
        {
            Error(result, "apiVersion", $"unsupported apiVersion '{manifest.ApiVersion}'. Expected '{LayoutManifest.CurrentApiVersion}'.");
            return result;
        }

        var dataSourceKeys = ConvertDataSources(result, usedIds, manifest.DataSources);

        if (manifest.Projects.Count == 0)
            Warning(result, "projects", "no projects. Applying in Replace mode leaves the dashboard empty.");

        for (int p = 0; p < manifest.Projects.Count; p++)
        {
            var projectManifest = manifest.Projects[p];
            var projectPath = $"projects[{p}]";

            var project = new ProjectState
            {
                Id = TakeId(result, usedIds, projectManifest.Id, $"{projectPath}.id"),
                CoreSettings = new ProjectCoreState { Name = RequireName(result, projectManifest.Name, $"{projectPath}.name", "My Project") },
                WorkflowIds = new List<Guid>(),
            };

            for (int w = 0; w < projectManifest.Workflows.Count; w++)
            {
                var workflow = ConvertWorkflow(result, usedIds, dataSourceKeys, projectManifest.Workflows[w], $"{projectPath}.workflows[{w}]");
                project.WorkflowIds.Add(workflow.Id);

                if (projectManifest.SelectedWorkflow != null
                    && string.Equals(projectManifest.Workflows[w].Name, projectManifest.SelectedWorkflow, StringComparison.OrdinalIgnoreCase))
                {
                    project.SelectedWorkflowId = workflow.Id;
                }
            }

            if (projectManifest.SelectedWorkflow != null && project.SelectedWorkflowId == null)
                Warning(result, $"{projectPath}.selectedWorkflow", $"no workflow named '{projectManifest.SelectedWorkflow}'. The first workflow is selected.");
            project.SelectedWorkflowId ??= project.WorkflowIds.Count > 0 ? project.WorkflowIds[0] : null;

            result.Projects.Add(project);
        }

        return result;
    }

    private Dictionary<string, DataSourceState> ConvertDataSources(LayoutImportResult result, HashSet<Guid> usedIds, List<DataSourceManifest>? manifests)
    {
        var byKey = new Dictionary<string, DataSourceState>(StringComparer.OrdinalIgnoreCase);
        if (manifests == null)
            return byKey;

        for (int i = 0; i < manifests.Count; i++)
        {
            var manifest = manifests[i];
            var path = $"dataSources[{i}]";

            var key = manifest.Key?.Trim() ?? "";
            if (!DataSourceKeyRegex.IsMatch(key))
            {
                Error(result, $"{path}.key", $"'{manifest.Key}' is not a valid key. Start with a letter and use letters, digits, '_' or '-'.");
                continue;
            }
            if (byKey.ContainsKey(key))
            {
                Error(result, $"{path}.key", $"duplicate data source key '{key}'.");
                continue;
            }
            if (!_dataSources.TryResolve(manifest.Type, out var info, out var typeError) || info == null)
            {
                Error(result, $"{path}.type", typeError ?? "unknown data source type.");
                continue;
            }

            var state = new DataSourceState
            {
                Id = TakeId(result, usedIds, manifest.Id, $"{path}.id"),
                PackageReference = _packageReferenceProvider(info.DataSourceType.Assembly) ?? DefaultPackageReference(info.DataSourceType.Assembly),
                CoreSettings = new DataSourceCoreState
                {
                    TypeName = info.DataSourceType.FullName,
                    Title = manifest.Title ?? info.DefaultTitle ?? info.Name ?? key,
                    IsDependentOnWidget = false,
                    DependencyWidget = null,
                },
                CustomSettigns = ConvertOptions(result, info.OptionType, manifest.Options, $"{path}.options",
                    DataSourceTypeRegistry.GetShortKey(info.DataSourceType)),
            };
            byKey[key] = state;
            result.DataSources.Add(state);
        }
        return byKey;
    }

    private WorkflowState ConvertWorkflow(LayoutImportResult result, HashSet<Guid> usedIds, Dictionary<string, DataSourceState> dataSourceKeys, WorkflowManifest manifest, string path)
    {
        var columns = manifest.Columns ?? DefaultColumns;
        if (columns < 1 || columns > 64)
        {
            Error(result, $"{path}.columns", $"columns must be between 1 and 64 (was {columns}).");
            columns = DefaultColumns;
        }
        var rows = manifest.Rows ?? DefaultRows;
        if (rows < 1)
        {
            Error(result, $"{path}.rows", $"rows must be 1 or more (was {rows}).");
            rows = DefaultRows;
        }

        var workflow = new WorkflowState
        {
            Id = TakeId(result, usedIds, manifest.Id, $"{path}.id"),
            CoreSettings = new WorkflowCoreState { Name = RequireName(result, manifest.Name, $"{path}.name", "My Workflow") },
            MaxColumns = columns,
            VisibleRows = rows,
            WidgetIds = new List<Guid>(),
        };

        var grid = new HashSet<(int Column, int Row)>();
        var pending = new List<(WidgetState State, string Path)>();

        // 1) 위치가 지정된 위젯 먼저 배치 (겹침 검사)
        for (int i = 0; i < manifest.Widgets.Count; i++)
        {
            var widgetPath = $"{path}.widgets[{i}]";
            var widgetManifest = manifest.Widgets[i];
            var widget = ConvertWidget(result, usedIds, dataSourceKeys, widgetManifest, widgetPath, columns);
            if (widget == null)
                continue;

            workflow.WidgetIds.Add(widget.Id);
            result.Widgets.Add(widget);

            bool hasColumn = widgetManifest.Column != null, hasRow = widgetManifest.Row != null;
            if (hasColumn != hasRow)
            {
                Error(result, widgetPath, "set both column and row, or neither (auto placement).");
                continue;
            }
            if (!hasColumn)
            {
                pending.Add((widget, widgetPath));
                continue;
            }

            var core = widget.CoreSettings;
            if (core.ColumnIndex < 0 || core.RowIndex < 0)
            {
                Error(result, widgetPath, "column and row must be 0 or more.");
                continue;
            }
            if (core.ColumnIndex + core.ColumnSpan > columns)
            {
                Error(result, widgetPath,
                    $"widget does not fit horizontally: column {core.ColumnIndex} + width {core.ColumnSpan} > columns {columns}.");
                continue;
            }

            foreach (var cell in Cells(core))
            {
                if (grid.Contains(cell))
                {
                    Error(result, widgetPath, $"overlaps another widget at column {cell.Column}, row {cell.Row}.");
                    break;
                }
            }
            foreach (var cell in Cells(core))
                grid.Add(cell);
        }

        // 2) 나머지는 위→아래, 왼→오른 순서로 처음 맞는 자리에 자동 배치
        foreach (var (widget, widgetPath) in pending)
        {
            var core = widget.CoreSettings;
            if (core.ColumnSpan > columns)
                continue; // ConvertWidget 에서 이미 오류 보고

            bool placed = false;
            for (int row = 0; row < MaxAutoPlaceRows && !placed; row++)
            {
                for (int column = 0; column + core.ColumnSpan <= columns && !placed; column++)
                {
                    core.ColumnIndex = column;
                    core.RowIndex = row;
                    if (Cells(core).All(c => !grid.Contains(c)))
                    {
                        foreach (var cell in Cells(core))
                            grid.Add(cell);
                        placed = true;
                        result.AutoPlacedWidgets.Add(widget.Id);
                    }
                }
            }
            if (!placed)
                Error(result, widgetPath, "could not find free space for auto placement.");
        }

        if (grid.Count > 0)
        {
            var bottom = grid.Max(c => c.Row) + 1;
            if (bottom > rows)
                Warning(result, path, $"widgets use {bottom} rows but only {rows} are visible; the rest needs scrolling.");
        }

        result.Workflows.Add(workflow);
        return workflow;
    }

    private WidgetState? ConvertWidget(LayoutImportResult result, HashSet<Guid> usedIds, Dictionary<string, DataSourceState> dataSourceKeys, WidgetManifest manifest, string path, int columns)
    {
        if (!_registry.TryResolve(manifest.Type, out var info, out var typeError) || info == null)
        {
            Error(result, $"{path}.type", typeError ?? "unknown widget type.");
            return null;
        }

        var width = manifest.Width ?? info.DefaultColumnSpan;
        var height = manifest.Height ?? info.DefaultRowSpan;
        CheckSpan(result, $"{path}.width", width, info.MinimumColumnSpan, info.MaximumColumnSpan);
        CheckSpan(result, $"{path}.height", height, info.MinimumRowSpan, info.MaximumRowSpan);
        if (width > columns)
            Error(result, $"{path}.width", $"width {width} is wider than the workflow ({columns} columns).");

        var background = manifest.Background;
        if (background != null && !ColorRegex.IsMatch(background))
        {
            Error(result, $"{path}.background", $"'{background}' is not a color. Use #RRGGBB or #AARRGGBB.");
            background = null;
        }

        var state = new WidgetState
        {
            Id = TakeId(result, usedIds, manifest.Id, $"{path}.id"),
            PackageReference = _packageReferenceProvider(info.WidgetContextType.Assembly) ?? DefaultPackageReference(info.WidgetContextType.Assembly),
            CoreSettings = new WidgetCoreState
            {
                TypeName = info.WidgetContextType.FullName!,
                ColumnIndex = manifest.Column ?? 0,
                RowIndex = manifest.Row ?? 0,
                ColumnSpan = width,
                RowSpan = height,
                Title = manifest.Title ?? info.DefaultTitle ?? info.Name ?? "",
                VisibleTitle = manifest.ShowTitle ?? info.DefaultVisibleTitle,
                UseDefaultBackgroundColor = background == null,
                BackgroundColor = background ?? "#FFFFFF",
                Tags = manifest.Tags ?? "",
            },
            CustomSettings = ConvertOptions(result, info.WidgetCustomSettingsType,
                ResolveDataSourceReferences(result, info.WidgetCustomSettingsType, manifest.Options, $"{path}.options", dataSourceKeys),
                $"{path}.options", WidgetTypeRegistry.GetShortKey(info.WidgetContextType)),
        };
        result.WidgetTypeKeys[state.Id] = _registry.GetPreferredKey(info);
        return state;
    }

    /// <summary>
    /// 데이터소스 참조 옵션(<see cref="ReferenceCoraDataSourcePropertyAttribute"/>)의 "@key" 를 선언된 데이터소스 Guid 로 바꾼다.
    /// 원본 매니페스트는 바꾸지 않는다.
    /// </summary>
    private JsonObject? ResolveDataSourceReferences(LayoutImportResult result, Type? settingsType, JsonObject? options, string path,
        Dictionary<string, DataSourceState> dataSourceKeys)
    {
        if (options == null || settingsType == null)
            return options;

        JsonObject? copy = null;
        foreach (var (property, attribute) in DataSourceReferenceProperties(settingsType))
        {
            var entry = options.FirstOrDefault(p => string.Equals(p.Key, property.Name, StringComparison.OrdinalIgnoreCase));
            if (entry.Key == null || entry.Value is not JsonValue value || !value.TryGetValue<string>(out var text) || !text.StartsWith('@'))
                continue;

            var at = $"{path}.{entry.Key}";
            var key = text[1..];
            if (!dataSourceKeys.TryGetValue(key, out var dataSource))
            {
                Error(result, at, $"unknown data source '{text}'. Declared: "
                    + (dataSourceKeys.Count == 0 ? "(none; add it under dataSources)" : string.Join(", ", dataSourceKeys.Keys.Select(k => "@" + k))));
                // 같은 자리에서 "Guid 로 바꿀 수 없음" 오류가 또 나지 않게 비운다 (오류가 있으면 어차피 쓰지 않는다).
                copy ??= (JsonObject)options.DeepClone();
                copy[entry.Key] = null;
                continue;
            }

            if (_dataSources.TryResolve(dataSource.CoreSettings.TypeName, out var dataSourceInfo, out _) && dataSourceInfo != null
                && attribute.DataSourceType != null && !attribute.DataSourceType.IsAssignableFrom(dataSourceInfo.DataSourceType))
            {
                var expected = _dataSources.All
                    .Where(i => attribute.DataSourceType.IsAssignableFrom(i.DataSourceType))
                    .Select(i => _dataSources.GetPreferredKey(i))
                    .ToList();
                Error(result, at, $"'{text}' is a {_dataSources.GetPreferredKey(dataSourceInfo)} data source, but this option needs "
                    + (expected.Count == 0 ? attribute.DataSourceType.Name
                        : expected.Count == 1 ? expected[0]
                        : "one of " + string.Join(", ", expected)) + ".");
                copy ??= (JsonObject)options.DeepClone();
                copy[entry.Key] = null;
                continue;
            }

            copy ??= (JsonObject)options.DeepClone();
            copy[entry.Key] = dataSource.Id.ToString();
        }
        return copy ?? options;
    }

    internal static IEnumerable<(PropertyInfo Property, ReferenceCoraDataSourcePropertyAttribute Attribute)> DataSourceReferenceProperties(Type settingsType)
    {
        foreach (var property in settingsType.GetProperties(BindingFlags.Public | BindingFlags.Instance))
        {
            if (property.GetCustomAttribute<ReferenceCoraDataSourcePropertyAttribute>() is { } attribute)
                yield return (property, attribute);
        }
    }

    private static object? ConvertOptions(LayoutImportResult result, Type? settingsType, JsonObject? options, string path, string ownerKey)
    {
        if (settingsType == null)
        {
            if (options != null && options.Count > 0)
                Warning(result, path, $"'{ownerKey}' has no options; ignored.");
            return null;
        }

        if (options == null)
            return Activator.CreateInstance(settingsType);

        try
        {
            return options.Deserialize(settingsType, JsonOptions) ?? Activator.CreateInstance(settingsType);
        }
        catch (JsonException e)
        {
            var at = string.IsNullOrEmpty(e.Path) || e.Path == "$" ? path : path + e.Path.TrimStart('$');
            Error(result, at, e.Message.Split(" Path:")[0]);
            return Activator.CreateInstance(settingsType);
        }
    }

    #endregion

    #region State -> Manifest

    /// <summary>
    /// 현재 대시보드 상태를 매니페스트로 내보낸다. id 가 포함되므로 다시 import 하면(Merge) 같은 프로젝트를 교체한다.
    /// </summary>
    public LayoutManifest ToManifest(AppDashboardState dashboard, List<LayoutDiagnostic>? diagnostics = null)
    {
        ArgumentNullException.ThrowIfNull(dashboard);
        diagnostics ??= new List<LayoutDiagnostic>();

        var workflows = dashboard.Workflows.GroupBy(w => w.Id).ToDictionary(g => g.Key, g => g.Last());
        var widgets = dashboard.Widgets.GroupBy(w => w.Id).ToDictionary(g => g.Key, g => g.Last());

        var manifest = new LayoutManifest();
        var references = new List<(JsonObject Options, string Property, string Path)>();
        for (int p = 0; p < dashboard.Projects.Count; p++)
        {
            var project = dashboard.Projects[p];
            var projectManifest = new ProjectManifest
            {
                Id = project.Id,
                Name = project.CoreSettings?.Name ?? "",
            };

            foreach (var workflowId in project.WorkflowIds)
            {
                if (!workflows.TryGetValue(workflowId, out var workflow))
                {
                    diagnostics.Add(new(LayoutDiagnosticSeverity.Warning, $"projects[{p}]", $"workflow {workflowId} is missing; skipped."));
                    continue;
                }

                var workflowManifest = new WorkflowManifest
                {
                    Id = workflow.Id,
                    Name = workflow.CoreSettings?.Name ?? "",
                    Columns = workflow.MaxColumns,
                    Rows = workflow.VisibleRows,
                };
                if (project.SelectedWorkflowId == workflow.Id)
                    projectManifest.SelectedWorkflow = workflowManifest.Name;

                foreach (var widgetId in workflow.WidgetIds)
                {
                    if (!widgets.TryGetValue(widgetId, out var widget))
                    {
                        diagnostics.Add(new(LayoutDiagnosticSeverity.Warning, $"projects[{p}]", $"widget {widgetId} is missing; skipped."));
                        continue;
                    }
                    workflowManifest.Widgets.Add(ToWidgetManifest(widget, diagnostics, $"projects[{p}]", references));
                }

                projectManifest.Workflows.Add(workflowManifest);
            }

            manifest.Projects.Add(projectManifest);
        }

        ExportDataSources(dashboard, manifest, references, diagnostics);
        return manifest;
    }

    /// <summary>
    /// 위젯이 가리키는 데이터소스만 dataSources 로 내보내고, 위젯 옵션의 Guid 를 "@key" 로 바꾼다.
    /// 아무 위젯도 가리키지 않는 데이터소스는 내보내지 않는다 (import 는 선언되지 않은 데이터소스를 지우지 않으므로 안전).
    /// </summary>
    private void ExportDataSources(AppDashboardState dashboard, LayoutManifest manifest,
        List<(JsonObject Options, string Property, string Path)> references, List<LayoutDiagnostic> diagnostics)
    {
        var saved = (dashboard.DataSources ?? new List<DataSourceState>())
            .Where(d => d != null)
            .GroupBy(d => d.Id)
            .ToDictionary(g => g.Key, g => g.Last());
        var keysById = new Dictionary<Guid, string>();
        var usedKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var (options, property, path) in references)
        {
            if (options[property] is not JsonValue value || !value.TryGetValue<string>(out var text) || !Guid.TryParse(text, out var id))
                continue;

            if (!saved.TryGetValue(id, out var dataSource))
            {
                diagnostics.Add(new(LayoutDiagnosticSeverity.Warning, path,
                    $"{property} points to data source {id}, which does not exist; the widget will pick or create one itself."));
                continue;
            }

            if (!keysById.TryGetValue(id, out var key))
            {
                var typeName = dataSource.CoreSettings?.TypeName;
                _dataSources.TryResolve(typeName, out var info, out _);
                var typeKey = info != null ? _dataSources.GetPreferredKey(info) : typeName ?? "dataSource";
                if (info == null)
                    diagnostics.Add(new(LayoutDiagnosticSeverity.Warning, path, $"data source type '{typeName}' is not loaded; exported as-is."));

                var baseKey = KeyFromTitle(dataSource.CoreSettings?.Title)
                    ?? MakeKey(info != null ? DataSourceTypeRegistry.GetShortKey(info.DataSourceType) : typeKey);
                key = baseKey;
                for (int n = 2; !usedKeys.Add(key); n++)
                    key = baseKey + n;
                keysById[id] = key;

                manifest.DataSources ??= new List<DataSourceManifest>();
                manifest.DataSources.Add(new DataSourceManifest
                {
                    Key = key,
                    Id = id,
                    Type = typeKey,
                    Title = dataSource.CoreSettings?.Title,
                    Options = OptionsToJson(dataSource.CustomSettigns, info?.OptionType),
                });
            }

            options[property] = "@" + key;
        }
    }

    /// <summary>"Work tasks" → "workTasks". 영문이 아닌 제목(예: 한글)은 null → 타입 이름으로 만든다.</summary>
    private static string? KeyFromTitle(string? title)
    {
        if (string.IsNullOrWhiteSpace(title))
            return null;
        var words = Regex.Split(title, "[^A-Za-z0-9]+").Where(w => w.Length > 0).ToArray();
        if (words.Length == 0 || words.Length > 4 || words.Sum(w => w.Length) != title.Count(char.IsLetterOrDigit))
            return null; // 영문/숫자가 아닌 글자가 섞여 있음
        var key = string.Concat(words.Select((w, i) => i == 0 ? w.ToLowerInvariant() : char.ToUpperInvariant(w[0]) + w[1..].ToLowerInvariant()));
        return char.IsAsciiLetter(key[0]) ? key : null;
    }

    private static string MakeKey(string typeKey)
    {
        var name = typeKey.Contains('.') ? typeKey[(typeKey.LastIndexOf('.') + 1)..] : typeKey;
        var key = new string(name.Where(c => char.IsAsciiLetterOrDigit(c) || c is '_' or '-').ToArray());
        if (key.Length == 0 || !char.IsAsciiLetter(key[0]))
            key = "dataSource" + key;
        return char.ToLowerInvariant(key[0]) + key[1..];
    }

    private WidgetManifest ToWidgetManifest(WidgetState widget, List<LayoutDiagnostic> diagnostics, string path,
        List<(JsonObject Options, string Property, string Path)> references)
    {
        var core = widget.CoreSettings ?? new WidgetCoreState();
        _registry.TryResolve(core.TypeName, out var info, out _);
        if (info == null)
            diagnostics.Add(new(LayoutDiagnosticSeverity.Warning, path, $"widget type '{core.TypeName}' is not loaded; exported as-is."));

        var options = OptionsToJson(widget.CustomSettings, info?.WidgetCustomSettingsType);
        if (options != null && info?.WidgetCustomSettingsType != null)
        {
            foreach (var (property, _) in DataSourceReferenceProperties(info.WidgetCustomSettingsType))
            {
                var name = JsonOptions.PropertyNamingPolicy!.ConvertName(property.Name);
                if (options.ContainsKey(name))
                    references.Add((options, name, path));
            }
        }

        return new WidgetManifest
        {
            Id = widget.Id,
            Type = info != null ? _registry.GetPreferredKey(info) : core.TypeName ?? "",
            Title = core.Title,
            ShowTitle = core.VisibleTitle,
            Column = core.ColumnIndex,
            Row = core.RowIndex,
            Width = core.ColumnSpan,
            Height = core.RowSpan,
            Background = core.UseDefaultBackgroundColor ? null : core.BackgroundColor,
            Tags = string.IsNullOrEmpty(core.Tags) ? null : core.Tags,
            Options = options,
        };
    }

    private static JsonObject? OptionsToJson(object? customSettings, Type? settingsType)
    {
        if (customSettings == null)
            return null;

        object? typed = customSettings;
        if (customSettings is JsonElement element)
        {
            if (settingsType == null)
                return JsonNode.Parse(element.GetRawText()) as JsonObject;
            // 저장 파일은 기본 직렬화(PascalCase, enum 숫자) 이므로 기본 옵션으로 읽는다.
            typed = element.Deserialize(settingsType);
        }
        if (typed == null)
            return null;

        var json = JsonSerializer.SerializeToNode(typed, typed.GetType(), JsonOptions) as JsonObject;
        // 토큰·비밀번호는 내보내지 않는다. 다시 가져오면(Merge) 기존 값을 이어 쓴다 (백서 D-29).
        SecretOptions.Remove(json, typed.GetType(), JsonOptions);
        return json;
    }

    #endregion

    #region Helpers

    private static IEnumerable<(int Column, int Row)> Cells(WidgetCoreState core)
    {
        for (int c = core.ColumnIndex; c < core.ColumnIndex + core.ColumnSpan; c++)
            for (int r = core.RowIndex; r < core.RowIndex + core.RowSpan; r++)
                yield return (c, r);
    }

    private static void CheckSpan(LayoutImportResult result, string path, int value, int min, int max)
    {
        // 위젯 정보에 min/max 가 0 으로 비어 있으면 1..∞ 로 본다.
        min = Math.Max(1, min);
        max = max <= 0 ? int.MaxValue : max;
        if (value < min || value > max)
            Error(result, path, $"must be between {min} and {(max == int.MaxValue ? "∞" : max)} for this widget (was {value}).");
    }

    private static Guid TakeId(LayoutImportResult result, HashSet<Guid> usedIds, Guid? requested, string path)
    {
        if (requested is Guid id && id != Guid.Empty)
        {
            if (usedIds.Add(id))
                return id;
            Error(result, path, $"duplicate id {id}.");
        }
        Guid generated;
        do { generated = Guid.NewGuid(); } while (!usedIds.Add(generated));
        return generated;
    }

    private static string RequireName(LayoutImportResult result, string? name, string path, string fallback)
    {
        if (!string.IsNullOrWhiteSpace(name))
            return name;
        Warning(result, path, $"name is empty; using '{fallback}'.");
        return fallback;
    }

    private static void Error(LayoutImportResult result, string path, string message)
        => result.Diagnostics.Add(new(LayoutDiagnosticSeverity.Error, path, message));

    private static void Warning(LayoutImportResult result, string path, string message)
        => result.Diagnostics.Add(new(LayoutDiagnosticSeverity.Warning, path, message));

    #endregion
}
