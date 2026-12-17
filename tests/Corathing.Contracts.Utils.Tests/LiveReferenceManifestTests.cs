using Corathing.Contracts.Attributes;
using Corathing.Contracts.Entries;
using Corathing.Contracts.Utils.Manifests;

namespace Corathing.Contracts.Utils.Tests;

// 기반 타입을 가리키는 참조: "실시간 데이터소스면 아무거나" (실제로는 LiveDataSourceContext).
public abstract class FakeLiveSourceBase { }
public class GaugeDataSourceContext : FakeLiveSourceBase { }
public class ProbeDataSourceContext : FakeLiveSourceBase { }
public class NotesDataSourceContext { }
public class TileWidgetContext { }

public class TileOption
{
    [ReferenceCoraDataSourceProperty(typeof(FakeLiveSourceBase))]
    public Guid? DataSourceId { get; set; }

    public string? Point { get; set; }
}

public class LiveReferenceManifestTests
{
    private static WidgetTypeRegistry Widgets => new(new ICoraWidgetInfo[]
    {
        new CoraWidgetInfo
        {
            WidgetContextType = typeof(TileWidgetContext),
            WidgetCustomSettingsType = typeof(TileOption),
            Name = "Tile",
            DefaultTitle = "Tile",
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
        new CoraDataSourceInfo { DataSourceType = typeof(GaugeDataSourceContext), Name = "Gauge", DefaultTitle = "Gauge" },
        new CoraDataSourceInfo { DataSourceType = typeof(ProbeDataSourceContext), Name = "Probe", DefaultTitle = "Probe" },
        new CoraDataSourceInfo { DataSourceType = typeof(NotesDataSourceContext), Name = "Notes", DefaultTitle = "Notes" },
    });

    [Fact]
    public void Reference_to_a_base_type_accepts_every_subtype_and_rejects_others()
    {
        const string yaml = """
            dataSources:
              - { key: pc, type: Gauge }
              - { key: api, type: Probe }
              - { key: notes, type: Notes }
            projects:
              - name: P
                workflows:
                  - name: W
                    widgets:
                      - { type: Tile, options: { dataSourceId: "@pc", point: cpu } }
                      - { type: Tile, options: { dataSourceId: "@api", point: value } }
                      - { type: Tile, options: { dataSourceId: "@notes" } }
            """;
        var diagnostics = new List<LayoutDiagnostic>();
        var manifest = LayoutManifestSerializer.Read(yaml, LayoutManifestFormat.Yaml, diagnostics)!;
        var result = new LayoutManifestConverter(Widgets, DataSources).ToState(manifest);

        var errors = result.Diagnostics.Where(d => d.Severity == LayoutDiagnosticSeverity.Error).ToList();
        var error = Assert.Single(errors);
        Assert.Equal("projects[0].workflows[0].widgets[2].options.dataSourceId", error.Path);
        Assert.Contains("needs one of Gauge, Probe", error.Message);
    }

    [Fact]
    public void Catalog_lists_every_subtype_for_a_base_type_reference()
    {
        var catalog = WidgetCatalog.Build(Widgets, DataSources);
        var reference = catalog["widgets"]![0]!["dataSourceReferences"]![0]!;

        Assert.Equal("dataSourceId", (string)reference["option"]!);
        Assert.Equal(new[] { "Gauge", "Probe" }, reference["dataSourceTypes"]!.AsArray().Select(t => (string)t!));
    }
}
