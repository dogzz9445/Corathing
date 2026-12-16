using System.Text.Json;

using Corathing.Contracts.Attributes;
using Corathing.Contracts.Bases;
using Corathing.Contracts.Configurations;
using Corathing.Contracts.Entries;
using Corathing.Contracts.Utils.Exetensions;
using Corathing.Contracts.Utils.Manifests;

namespace Corathing.Contracts.Utils.Tests;

// ---- 테스트용 가짜 위젯 (실제 WidgetContext 를 상속할 필요 없음: 레지스트리는 타입 이름만 본다) ----
public class LinkWidgetContext { }
public class NoteWidgetViewModel { }

public enum LinkKind { Files, Folders, Links }

public class LinkOption
{
    public LinkKind Kind { get; set; } = LinkKind.Files;
    public List<string>? Links { get; set; }

    [ReferenceCoraDataSourceProperty(typeof(object))]
    public Guid? AppDataSourceId { get; set; }
}

public class LayoutManifestTests
{
    private static readonly CoraWidgetInfo LinkInfo = new()
    {
        WidgetContextType = typeof(LinkWidgetContext),
        WidgetCustomSettingsType = typeof(LinkOption),
        Name = "Link",
        Description = "Opens links",
        DefaultTitle = "Links",
        DefaultVisibleTitle = true,
        DefaultColumnSpan = 4,
        DefaultRowSpan = 2,
        MinimumColumnSpan = 1,
        MinimumRowSpan = 1,
        MaximumColumnSpan = 8,
        MaximumRowSpan = 8,
    };

    private static readonly CoraWidgetInfo NoteInfo = new()
    {
        WidgetContextType = typeof(NoteWidgetViewModel),
        Name = "Note",
        DefaultTitle = "Note",
        DefaultColumnSpan = 2,
        DefaultRowSpan = 2,
        MinimumColumnSpan = 1,
        MinimumRowSpan = 1,
        MaximumColumnSpan = 16,
        MaximumRowSpan = 16,
    };

    private static LayoutManifestConverter CreateConverter()
        => new(new WidgetTypeRegistry(new ICoraWidgetInfo[] { LinkInfo, NoteInfo }));

    private static LayoutManifest Read(string yaml)
    {
        var diagnostics = new List<LayoutDiagnostic>();
        var manifest = LayoutManifestSerializer.Read(yaml, LayoutManifestFormat.Yaml, diagnostics);
        Assert.True(manifest != null, string.Join("\n", diagnostics));
        return manifest!;
    }

    private const string SampleYaml = """
        apiVersion: corathing.layout/v1
        projects:
          - name: Work
            selectedWorkflow: Daily
            workflows:
              - name: Setup
                widgets:
                  - type: note
              - name: Daily
                columns: 12
                widgets:
                  - type: Link
                    title: Repos
                    column: 0
                    row: 0
                    width: 6
                    options:
                      kind: Links
                      links: [https://github.com, "https://example.com"]
                  - type: Note
                  - type: Note
                    background: "#112233"
                    showTitle: false
        """;

    [Fact]
    public void Yaml_manifest_converts_to_state_with_auto_placement_and_typed_options()
    {
        var result = CreateConverter().ToState(Read(SampleYaml));

        Assert.False(result.HasErrors, string.Join("\n", result.Diagnostics));
        var project = Assert.Single(result.Projects);
        Assert.Equal("Work", project.CoreSettings.Name);
        Assert.Equal(2, project.WorkflowIds.Count);

        var daily = result.Workflows.Single(w => w.CoreSettings.Name == "Daily");
        Assert.Equal(daily.Id, project.SelectedWorkflowId);
        Assert.Equal(12, daily.MaxColumns);
        Assert.Equal(3, daily.WidgetIds.Count);

        var widgets = daily.WidgetIds.Select(id => result.Widgets.Single(w => w.Id == id)).ToList();

        var link = widgets[0];
        Assert.Equal(typeof(LinkWidgetContext).FullName, link.CoreSettings.TypeName);
        Assert.Equal("Repos", link.CoreSettings.Title);
        Assert.Equal((0, 0, 6, 2), (link.CoreSettings.ColumnIndex, link.CoreSettings.RowIndex, link.CoreSettings.ColumnSpan, link.CoreSettings.RowSpan));
        var option = Assert.IsType<LinkOption>(link.CustomSettings);
        Assert.Equal(LinkKind.Links, option.Kind);
        Assert.Equal(new[] { "https://github.com", "https://example.com" }, option.Links);

        // 자동 배치: Link(0..5) 오른쪽 빈자리부터 채운다.
        Assert.Equal((6, 0), (widgets[1].CoreSettings.ColumnIndex, widgets[1].CoreSettings.RowIndex));
        Assert.Equal((8, 0), (widgets[2].CoreSettings.ColumnIndex, widgets[2].CoreSettings.RowIndex));
        Assert.Equal("Note", widgets[1].CoreSettings.Title); // 기본 제목
        Assert.True(widgets[1].CoreSettings.UseDefaultBackgroundColor);
        Assert.False(widgets[2].CoreSettings.UseDefaultBackgroundColor);
        Assert.Equal("#112233", widgets[2].CoreSettings.BackgroundColor);
        Assert.False(widgets[2].CoreSettings.VisibleTitle);
    }

    [Fact]
    public void Problems_are_reported_as_diagnostics_with_paths()
    {
        const string yaml = """
            projects:
              - name: P
                workflows:
                  - name: W
                    columns: 8
                    widgets:
                      - type: Lnk
                      - type: Link
                        column: 0
                        row: 0
                      - type: Link
                        column: 2
                        row: 1
                      - type: Link
                        column: 6
                        row: 4
                      - type: Note
                        column: 3
                      - type: Link
                        options:
                          colour: red
                      - type: Note
                        background: blue
            """;

        var result = CreateConverter().ToState(Read(yaml));
        var errors = result.Diagnostics.Where(d => d.Severity == LayoutDiagnosticSeverity.Error).ToList();
        var w = "projects[0].workflows[0].widgets";

        Assert.Contains(errors, d => d.Path == $"{w}[0].type" && d.Message.Contains("Did you mean 'Link'"));
        Assert.Contains(errors, d => d.Path == $"{w}[2]" && d.Message.Contains("overlaps"));
        Assert.Contains(errors, d => d.Path == $"{w}[3]" && d.Message.Contains("does not fit horizontally"));
        Assert.Contains(errors, d => d.Path == $"{w}[4]" && d.Message.Contains("both column and row"));
        Assert.Contains(errors, d => d.Path.StartsWith($"{w}[5].options") && d.Message.Contains("colour"));
        Assert.Contains(errors, d => d.Path == $"{w}[6].background");
        Assert.True(result.HasErrors);
        Assert.Throws<InvalidOperationException>(() => result.ApplyTo(new AppDashboardState(), LayoutImportMode.Replace));
    }

    [Fact]
    public void Unknown_manifest_keys_and_bad_yaml_are_errors()
    {
        var diagnostics = new List<LayoutDiagnostic>();
        Assert.Null(LayoutManifestSerializer.Read("projects:\n  - name: P\n    workflowz: []\n", LayoutManifestFormat.Yaml, diagnostics));
        Assert.Contains(diagnostics, d => d.Message.Contains("workflowz"));

        diagnostics.Clear();
        Assert.Null(LayoutManifestSerializer.Read("projects: [\n", LayoutManifestFormat.Yaml, diagnostics));
        Assert.Contains(diagnostics, d => d.Message.Contains("YAML syntax error"));
    }

    [Fact]
    public void Quoted_yaml_scalars_stay_strings()
    {
        var manifest = Read("""
            projects:
              - name: "123"
                workflows:
                  - name: "true"
                    widgets: []
            """);
        Assert.Equal("123", manifest.Projects[0].Name);
        Assert.Equal("true", manifest.Projects[0].Workflows[0].Name);
    }

    [Theory]
    [InlineData(LayoutManifestFormat.Yaml)]
    [InlineData(LayoutManifestFormat.Json)]
    public void Export_then_import_round_trips_ids_layout_and_options(LayoutManifestFormat format)
    {
        var converter = CreateConverter();
        var first = converter.ToState(Read(SampleYaml));
        var dashboard = new AppDashboardState();
        first.ApplyTo(dashboard, LayoutImportMode.Replace);

        // 저장 파일에서 읽은 것처럼 CustomSettings 를 JsonElement 로 바꿔서도 export 되는지 확인
        foreach (var widget in dashboard.Widgets.Where(w => w.CustomSettings != null))
            widget.CustomSettings = JsonSerializer.SerializeToElement(widget.CustomSettings);

        var text = LayoutManifestSerializer.Write(converter.ToManifest(dashboard), format);
        Assert.Contains("Links", text); // enum 은 이름으로

        var diagnostics = new List<LayoutDiagnostic>();
        var reread = LayoutManifestSerializer.Read(text, format, diagnostics);
        Assert.True(reread != null, string.Join("\n", diagnostics));
        var second = converter.ToState(reread!);
        Assert.False(second.HasErrors, string.Join("\n", second.Diagnostics));

        Assert.Equal(first.Projects.Select(p => p.Id), second.Projects.Select(p => p.Id));
        Assert.Equal(first.Projects[0].SelectedWorkflowId, second.Projects[0].SelectedWorkflowId);
        foreach (var original in first.Widgets)
        {
            var copy = second.Widgets.Single(w => w.Id == original.Id);
            Assert.Equal(
                (original.CoreSettings.TypeName, original.CoreSettings.ColumnIndex, original.CoreSettings.RowIndex,
                 original.CoreSettings.ColumnSpan, original.CoreSettings.RowSpan, original.CoreSettings.Title,
                 original.CoreSettings.VisibleTitle, original.CoreSettings.UseDefaultBackgroundColor),
                (copy.CoreSettings.TypeName, copy.CoreSettings.ColumnIndex, copy.CoreSettings.RowIndex,
                 copy.CoreSettings.ColumnSpan, copy.CoreSettings.RowSpan, copy.CoreSettings.Title,
                 copy.CoreSettings.VisibleTitle, copy.CoreSettings.UseDefaultBackgroundColor));
        }
        var link = Assert.IsType<LinkOption>(second.Widgets.Single(w => w.CoreSettings.Title == "Repos").CustomSettings);
        Assert.Equal(LinkKind.Links, link.Kind);
        Assert.Equal(2, link.Links!.Count);
    }

    [Fact]
    public void Merge_replaces_only_projects_with_same_id_and_keeps_data_sources()
    {
        var converter = CreateConverter();
        var dashboard = new AppDashboardState();
        dashboard.DataSources.Add(new DataSourceState { Id = Guid.NewGuid() });
        converter.ToState(Read(SampleYaml)).ApplyTo(dashboard, LayoutImportMode.Replace);
        var workId = dashboard.Projects[0].Id;

        var other = converter.ToState(Read("projects:\n  - name: Home\n    workflows:\n      - name: Main\n        widgets:\n          - type: Note\n"));
        other.ApplyTo(dashboard, LayoutImportMode.Merge);
        Assert.Equal(2, dashboard.Projects.Count);
        Assert.Equal(workId, dashboard.SelectedProjectId);

        // 같은 id 로 다시 넣으면 그 프로젝트만 교체되고 이전 워크플로우/위젯은 정리된다.
        var replaceWork = converter.ToState(Read($"projects:\n  - id: {workId}\n    name: Work v2\n    workflows: []\n"));
        replaceWork.ApplyTo(dashboard, LayoutImportMode.Merge);

        Assert.Equal(new[] { "Home", "Work v2" }, dashboard.Projects.Select(p => p.CoreSettings.Name).OrderBy(n => n));
        Assert.Single(dashboard.Workflows);
        Assert.Single(dashboard.Widgets);
        Assert.Single(dashboard.DataSources);
        Assert.True(dashboard.CachedProjects.ContainsKey(workId));
    }

    [Fact]
    public void Catalog_describes_types_sizes_option_schema_and_data_source_references()
    {
        var catalog = WidgetCatalog.Build(new WidgetTypeRegistry(new ICoraWidgetInfo[] { LinkInfo, NoteInfo }));
        var json = catalog.ToJsonString();

        var widgets = catalog["widgets"]!.AsArray();
        Assert.Equal(new[] { "Link", "Note" }, widgets.Select(w => (string)w!["type"]!));

        var link = widgets[0]!;
        Assert.Equal(4, (int)link["size"]!["defaultWidth"]!);
        var kindSchema = link["optionsSchema"]!["properties"]!["kind"]!;
        Assert.Contains("Links", kindSchema.ToJsonString());
        Assert.Equal("appDataSourceId", (string)link["dataSourceReferences"]![0]!["option"]!);
        Assert.Equal("Files", (string)link["defaultOptions"]!["kind"]!);
        Assert.Null(widgets[1]!["optionsSchema"]);
        Assert.Contains("corathing.layout/v1", json);
    }

    [Fact]
    public void Ambiguous_short_keys_require_full_type_name()
    {
        var other = new CoraWidgetInfo { WidgetContextType = typeof(Other.LinkWidgetContext), DefaultColumnSpan = 1, DefaultRowSpan = 1 };
        var registry = new WidgetTypeRegistry(new ICoraWidgetInfo[] { LinkInfo, other });

        Assert.False(registry.TryResolve("Link", out _, out var error));
        Assert.Contains("ambiguous", error);
        Assert.True(registry.TryResolve(typeof(Other.LinkWidgetContext).FullName, out var info, out _));
        Assert.Same(other, info);
        Assert.Equal(typeof(Other.LinkWidgetContext).FullName, registry.GetPreferredKey(other));
    }

    [Fact]
    public void CloneAsNew_makes_independent_copy_and_keeps_data_source_reference()
    {
        var dataSourceId = Guid.NewGuid();
        var source = new WidgetState
        {
            Id = Guid.NewGuid(),
            PackageReference = new PackageReferenceState { AssemblyName = "A" },
            CoreSettings = new WidgetCoreState { Title = "T", ColumnIndex = 3, RowSpan = 2 },
            CustomSettings = new LinkOption { Links = new() { "x" }, AppDataSourceId = dataSourceId },
        };

        var clone = source.CloneAsNew();
        var cloneOption = Assert.IsType<LinkOption>(clone.CustomSettings);
        cloneOption.Links!.Add("y");
        clone.CoreSettings.Title = "changed";
        clone.PackageReference.AssemblyName = "B";

        Assert.NotEqual(source.Id, clone.Id);
        Assert.Equal(3, clone.CoreSettings.ColumnIndex);
        Assert.Equal("T", source.CoreSettings.Title);
        Assert.Equal("A", source.PackageReference.AssemblyName);
        Assert.Single(((LinkOption)source.CustomSettings).Links!);
        Assert.Equal(dataSourceId, cloneOption.AppDataSourceId);

        var fromDisk = new WidgetState { Id = Guid.NewGuid(), CoreSettings = new(), CustomSettings = JsonSerializer.SerializeToElement(new LinkOption()) };
        Assert.IsType<JsonElement>(fromDisk.CloneAsNew().CustomSettings);
    }

    [Fact]
    public void Documentation_example_manifest_parses()
    {
        var dir = AppContext.BaseDirectory;
        while (dir != null && !File.Exists(Path.Combine(dir, "Corathing.sln")))
            dir = Path.GetDirectoryName(dir);
        Assert.NotNull(dir);

        var path = Path.Combine(dir!, "docs", "design", "examples", "developer-dashboard.yaml");
        var diagnostics = new List<LayoutDiagnostic>();
        var text = File.ReadAllText(path);
        var manifest = LayoutManifestSerializer.Read(text, LayoutManifestSerializer.DetectFormat(path, text), diagnostics);

        Assert.Empty(diagnostics);
        Assert.NotNull(manifest);
        var daily = manifest!.Projects[0].Workflows[0];
        Assert.Equal("Daily", daily.Name);
        Assert.Equal("Dark", daily.Widgets[1].Options!["independentTheme"]!.GetValue<string>());
        Assert.Equal(300, daily.Widgets[1].Options!["autoReloadInterval"]!.GetValue<int>());
    }
}
