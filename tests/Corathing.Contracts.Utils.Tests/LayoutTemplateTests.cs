using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

using Corathing.Contracts.Utils.Manifests;
using Corathing.Widgets.Basics.DataSources.HttpDevices;
using Corathing.Widgets.Basics.DataSources.Links;
using Corathing.Widgets.Basics.DataSources.Obs;
using Corathing.Widgets.Basics.DataSources.Sockets;

namespace Corathing.Contracts.Utils.Tests;

/// <summary>자리표시자 값을 사전으로 주는 가짜 환경.</summary>
internal sealed class FakeEnvironment(params (string Reference, string Value)[] values) : ITemplateEnvironment
{
    private readonly Dictionary<string, string> _values = values.ToDictionary(v => v.Reference, v => v.Value, StringComparer.OrdinalIgnoreCase);

    public bool TryResolve(string kind, string name, out string value)
        => _values.TryGetValue($"{kind}:{name}", out value!);
}

public class LayoutTemplateTests
{
    private const string TemplateYaml = """
        apiVersion: corathing.layout/v1
        template:
          id: sample
          name: Sample
          description: A sample.
          translations:
            ko:
              name: 샘플
              description: 예제.
              text:
                Home: 홈
                Today: 오늘
                Docs: 문서
                Lights: 조명
                lights: 번역되면 안 됨
        dataSources:
          - key: room
            type: Variables
            title: Home
            options:
              variables:
                - id: lights
                  name: Lights
        projects:
          - name: Home
            selectedWorkflow: Today
            workflows:
              - name: Today
                widgets:
                  - type: Opener
                    title: Docs
                    options:
                      folders: ["${folder:documents}", "${folder:missing}", "C:\\fixed"]
                      files: "${app:missing}"
                  - type: Opener
                    title: VS Code
                    requires: [app:vscode]
                    options:
                      files: ["${app:vscode}"]
                  - type: Toggle
                    options:
                      dataSourceId: "@room"
                      point: lights
                      label: Lights
                  - type: ActionButton
                    options:
                      dataSourceId: "@room"
                      action: set
                      label: Lights
                      arguments:
                        point: lights
                        value: Lights
                  - type: Note
                    title: "costs $${price} on ${machine:name}"
        """;

    private static LayoutManifest Instantiate(string yaml, ITemplateEnvironment environment, string? language, List<LayoutDiagnostic> diagnostics)
    {
        var manifest = LayoutManifestSerializer.Read(yaml, LayoutManifestFormat.Yaml, diagnostics, new LayoutTemplateOptions(environment, language));
        Assert.NotNull(manifest);
        return manifest!;
    }

    [Fact]
    public void Placeholders_are_filled_and_unresolved_values_are_left_out()
    {
        var diagnostics = new List<LayoutDiagnostic>();
        var manifest = Instantiate(TemplateYaml, new FakeEnvironment(("folder:documents", @"C:\Users\me\Documents"), ("machine:name", "PC1")), null, diagnostics);

        var widgets = manifest.Projects[0].Workflows[0].Widgets;
        // requires 가 없는 VS Code 위젯은 빠진다
        Assert.Equal(new[] { "Opener", "Toggle", "ActionButton", "Note" }, widgets.Select(w => w.Type));
        var folders = widgets[0].Options!["folders"]!.AsArray().Select(n => n!.GetValue<string>());
        Assert.Equal(new[] { @"C:\Users\me\Documents", @"C:\fixed" }, folders);
        Assert.False(widgets[0].Options!.ContainsKey("files"));
        Assert.Equal("costs ${price} on PC1", widgets[3].Title);

        Assert.All(diagnostics, d => Assert.Equal(LayoutDiagnosticSeverity.Warning, d.Severity));
        Assert.Contains(diagnostics, d => d.Path == "projects[0].workflows[0].widgets[1]" && d.Message.Contains("app:vscode"));
        Assert.Contains(diagnostics, d => d.Path == "projects[0].workflows[0].widgets[0].options.folders[1]" && d.Message.Contains("folder:missing"));
        Assert.Contains(diagnostics, d => d.Path == "projects[0].workflows[0].widgets[0].options.files");
    }

    [Fact]
    public void Required_things_that_exist_keep_the_widget_and_requires_is_dropped()
    {
        var diagnostics = new List<LayoutDiagnostic>();
        var manifest = Instantiate(TemplateYaml, new FakeEnvironment(("app:vscode", @"C:\Code.exe")), null, diagnostics);

        var vscode = manifest.Projects[0].Workflows[0].Widgets.Single(w => w.Title == "VS Code");
        Assert.Null(vscode.Requires);
        Assert.Equal(@"C:\Code.exe", vscode.Options!["files"]![0]!.GetValue<string>());
    }

    [Fact]
    public void Text_is_translated_except_identifiers_and_references()
    {
        var diagnostics = new List<LayoutDiagnostic>();
        var manifest = Instantiate(TemplateYaml, new FakeEnvironment(), "ko-KR", diagnostics);

        var project = manifest.Projects[0];
        Assert.Equal("홈", project.Name);
        Assert.Equal("오늘", project.Workflows[0].Name);
        Assert.Equal("오늘", project.SelectedWorkflow); // 이름과 함께 바뀌어야 가리키는 게 유지된다
        Assert.Equal("홈", manifest.DataSources![0].Title);

        var variable = manifest.DataSources[0].Options!["variables"]![0]!;
        Assert.Equal("lights", variable["id"]!.GetValue<string>());
        Assert.Equal("조명", variable["name"]!.GetValue<string>());

        var toggle = project.Workflows[0].Widgets.Single(w => w.Type == "Toggle");
        Assert.Equal("lights", toggle.Options!["point"]!.GetValue<string>());
        Assert.Equal("조명", toggle.Options!["label"]!.GetValue<string>());
        Assert.Equal("@room", toggle.Options!["dataSourceId"]!.GetValue<string>());
        Assert.Equal("Toggle", toggle.Type);

        // 액션 인자는 장치·프로그램에 그대로 가는 값이라 번역하지 않는다 (예: OBS 장면 이름).
        var button = project.Workflows[0].Widgets.Single(w => w.Type == "ActionButton");
        Assert.Equal("조명", button.Options!["label"]!.GetValue<string>());
        Assert.Equal("Lights", button.Options!["arguments"]!["value"]!.GetValue<string>());
    }

    [Fact]
    public void Plain_manifests_are_not_touched_even_with_template_options()
    {
        const string yaml = """
            projects:
              - name: Home
                workflows:
                  - name: W
                    widgets:
                      - type: Note
                        title: "echo ${folder:documents}"
            """;
        var diagnostics = new List<LayoutDiagnostic>();
        var manifest = Instantiate(yaml, new FakeEnvironment(("folder:documents", "X")), "ko", diagnostics);

        Assert.Empty(diagnostics);
        Assert.Equal("echo ${folder:documents}", manifest.Projects[0].Workflows[0].Widgets[0].Title);
    }

    [Fact]
    public void Reading_without_template_options_keeps_the_template_as_written()
    {
        var diagnostics = new List<LayoutDiagnostic>();
        var manifest = LayoutManifestSerializer.Read(TemplateYaml, LayoutManifestFormat.Yaml, diagnostics);

        Assert.Empty(diagnostics);
        Assert.Equal("sample", manifest!.Template!.Id);
        Assert.Equal(5, manifest.Projects[0].Workflows[0].Widgets.Count);
        Assert.Equal(new[] { "app:vscode" }, manifest.Projects[0].Workflows[0].Widgets[1].Requires);
    }

    [Theory]
    [InlineData("ko-KR", "샘플")]
    [InlineData("ko", "샘플")]
    [InlineData("en-US", "Sample")]
    [InlineData(null, "Sample")]
    public void Template_name_follows_the_language(string? language, string expected)
    {
        var manifest = LayoutManifestSerializer.Read(TemplateYaml, LayoutManifestFormat.Yaml, new List<LayoutDiagnostic>());
        Assert.Equal(expected, manifest!.Template!.GetName(language));
    }

    [Fact]
    public void Environment_finds_existing_folders_apps_and_ports()
    {
        var existingDirectories = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            @"H:\me\Documents",
            Path.Combine(@"H:\me", "Projects"),
            @"C:\src",
        };
        var existingFiles = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            @"P:\Microsoft VS Code\Code.exe",
        };
        var environment = new TemplateEnvironment(
            serialPorts: () => ["COM7", "COM3"],
            fileExists: existingFiles.Contains,
            directoryExists: existingDirectories.Contains,
            expandEnvironmentVariables: s => s.Replace("%LOCALAPPDATA%", @"L:").Replace("%ProgramFiles%", "P:"),
            specialFolder: f => f switch
            {
                Environment.SpecialFolder.UserProfile => @"H:\me",
                Environment.SpecialFolder.MyDocuments => @"H:\me\Documents",
                _ => "",
            },
            machineName: "PC1");

        Assert.True(environment.TryResolve("folder", "documents", out var documents));
        Assert.Equal(@"H:\me\Documents", documents);
        Assert.True(environment.TryResolve("folder", "repos", out var repos)); // 후보 중 처음 있는 것
        Assert.Equal(Path.Combine(@"H:\me", "Projects"), repos);
        Assert.False(environment.TryResolve("folder", "desktop", out _));

        Assert.True(environment.TryResolve("app", "VSCode", out var code));
        Assert.Equal(@"P:\Microsoft VS Code\Code.exe", code);
        Assert.False(environment.TryResolve("app", "terminal", out _));
        Assert.False(environment.TryResolve("app", "nothing", out _));
        Assert.False(environment.TryResolve("app", "edge", out _)); // %ProgramFiles(x86)% 이 안 풀림 → 경로로 쓰지 않는다

        Assert.True(environment.TryResolve("serial", "first", out var port));
        Assert.Equal("COM3", port);
        Assert.True(environment.TryResolve("machine", "name", out var machine));
        Assert.Equal("PC1", machine);
        Assert.False(environment.TryResolve("weather", "today", out _));
    }

    [Fact]
    public void Library_orders_templates_and_lets_user_templates_replace_bundled_ones()
    {
        var root = Path.Combine(Path.GetTempPath(), "corathing-templates-" + Guid.NewGuid().ToString("N"));
        var bundled = Path.Combine(root, "bundled");
        var user = Path.Combine(root, "user");
        Directory.CreateDirectory(bundled);
        Directory.CreateDirectory(user);
        try
        {
            File.WriteAllText(Path.Combine(bundled, "a.yaml"), "template: { id: a, name: Alpha, order: 20 }\nprojects: []\n");
            File.WriteAllText(Path.Combine(bundled, "b.yaml"), "template: { id: b, name: Beta, order: 10 }\nprojects: []\n");
            File.WriteAllText(Path.Combine(bundled, "broken.yaml"), "projects: [\n");
            File.WriteAllText(Path.Combine(bundled, "notes.txt"), "not a template");
            File.WriteAllText(Path.Combine(user, "mine.yaml"), "template: { id: a, name: My alpha, order: 5 }\nprojects: []\n");
            File.WriteAllText(Path.Combine(user, "plain.json"), """{ "projects": [] }""");

            var problems = new List<LayoutDiagnostic>();
            var entries = LayoutTemplateLibrary.Load([bundled, user, Path.Combine(root, "missing")], problems);

            Assert.Equal(new[] { "a", "b", "plain" }, entries.Select(e => e.Id));
            Assert.Equal("My alpha", entries[0].Info.Name);
            Assert.True(entries[0].IsUserTemplate);
            Assert.False(entries[1].IsUserTemplate);
            Assert.False(entries[2].IsTemplate); // template 블록 없는 일반 매니페스트
            Assert.Equal("plain", entries[2].Info.Name);
            Assert.Contains(problems, p => p.Path.StartsWith("broken.yaml"));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }
}

/// <summary>앱에 딸린 템플릿(src/Apps/Corathing.Organizer.WPF/Templates). 진짜 위젯 타입으로의 검증은 CI 가 게시본으로 한다.</summary>
public class BundledTemplateTests
{
    private static string RepositoryRoot()
    {
        var dir = AppContext.BaseDirectory;
        while (dir != null && !File.Exists(Path.Combine(dir, "Corathing.sln")))
            dir = Path.GetDirectoryName(dir);
        Assert.NotNull(dir);
        return dir!;
    }

    private static string TemplateFolder() => Path.Combine(RepositoryRoot(), "src", "Apps", "Corathing.Organizer.WPF", "Templates");

    public static TheoryData<string> TemplateFiles()
    {
        var data = new TheoryData<string>();
        foreach (var file in Directory.EnumerateFiles(TemplateFolder(), "*.yaml").Order())
            data.Add(Path.GetFileName(file));
        return data;
    }

    /// <summary>Basics 소스에서 위젯·데이터소스 타입 키를 모은다 (오타 검사용으로 넉넉하게: 추상 클래스도 들어간다).</summary>
    private static (HashSet<string> Widgets, HashSet<string> DataSources) KnownTypeKeys()
    {
        var widgets = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var dataSources = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var basics = Path.Combine(RepositoryRoot(), "src", "Widgets", "Corathing.Widgets.Basics");
        foreach (var file in Directory.EnumerateFiles(basics, "*.cs", SearchOption.AllDirectories))
        {
            var text = File.ReadAllText(file);
            // 위젯 컨텍스트는 ...WidgetContext / ...WidgetViewModel 이름 규칙을 따른다 (WidgetTypeRegistry 가 접미사를 떼어 키로 쓴다).
            foreach (Match m in Regex.Matches(text, @"class\s+(\w+?)(WidgetContext|WidgetViewModel)\b"))
                widgets.Add(m.Groups[1].Value);
            foreach (Match m in Regex.Matches(text, @"class\s+(\w+?)DataSourceContext\b"))
                dataSources.Add(m.Groups[1].Value);
        }
        return (widgets, dataSources);
    }

    [Fact]
    public void There_are_templates_for_everyday_work_devices_broadcast_and_home()
    {
        var entries = LayoutTemplateLibrary.Load([TemplateFolder()]);
        var categories = entries.Select(e => e.Info.Category).ToHashSet();
        Assert.Contains("Everyday", categories);
        Assert.Contains("Work", categories);
        Assert.Contains("Devices", categories);
        Assert.Contains("Broadcast", categories);
        Assert.Contains("Home", categories);
        Assert.Equal("everyday", entries[0].Id); // 갤러리 첫 번째 = 처음 실행에 고르기 쉬운 것
    }

    /// <summary>
    /// 장치 데이터소스 옵션을 진짜 옵션 클래스로 읽어 본다 (철자가 틀린 옵션, 잘못된 장치 포인트·요청 줄).
    /// 나머지 타입의 옵션은 CI 가 게시본 --validate-layout 으로 검사한다.
    /// </summary>
    [Theory]
    [MemberData(nameof(TemplateFiles))]
    public void Bundled_device_data_sources_have_valid_options(string fileName)
    {
        var diagnostics = new List<LayoutDiagnostic>();
        var manifest = LayoutManifestSerializer.Read(File.ReadAllText(Path.Combine(TemplateFolder(), fileName)),
            LayoutManifestFormat.Yaml, diagnostics, new LayoutTemplateOptions(new FakeEnvironment(("serial:first", "COM3")), "en-US"));
        Assert.NotNull(manifest);

        foreach (var dataSource in manifest!.DataSources ?? [])
        {
            var json = dataSource.Options?.ToJsonString() ?? "{}";
            T Read<T>() => System.Text.Json.JsonSerializer.Deserialize<T>(json, LayoutManifestConverter.JsonOptions)!;
            var problems = new List<string>();
            switch (dataSource.Type)
            {
                case "Socket":
                    problems.AddRange(new DevicePointMap(Read<SocketDataSourceOption>().Points, LinkPoints.Reserved).Problems);
                    break;
                case "HttpDevice":
                    var http = Read<HttpDeviceDataSourceOption>();
                    var map = new DevicePointMap(http.Points, HttpDevicePoints.Reserved);
                    problems.AddRange(map.Problems);
                    foreach (var request in map.Definitions.SelectMany(d => new[] { d.Set, d.Query }).OfType<string>())
                    {
                        if (!HttpDeviceRequest.TryParse(request, out var parsed, out var error))
                            problems.Add(error!);
                        else if (!parsed.TryResolve(http.BaseUrl, out _, out error))
                            problems.Add(error!);
                    }
                    break;
                case "Obs":
                    ObsDataSourceContext.ValidInputs(Read<ObsDataSourceOption>().AudioInputs, problems);
                    break;
            }
            Assert.True(problems.Count == 0, $"{fileName} @{dataSource.Key}: {string.Join("; ", problems)}");
        }
    }

    [Theory]
    [MemberData(nameof(TemplateFiles))]
    public void Bundled_template_is_well_formed(string fileName)
    {
        var path = Path.Combine(TemplateFolder(), fileName);
        var text = File.ReadAllText(path);
        // 아래 글자 검사는 주석 줄을 빼고 한다 (주석의 사용법 예시는 검사 대상이 아니다).
        var body = string.Join("\n", text.Split('\n').Where(line => !line.TrimStart().StartsWith('#')));

        // 원문: template 블록, 파일 이름 = id, 한국어 번역
        var raw = LayoutManifestSerializer.Read(text, LayoutManifestFormat.Yaml, new List<LayoutDiagnostic>());
        Assert.NotNull(raw);
        Assert.NotNull(raw!.Template);
        Assert.Equal(Path.GetFileNameWithoutExtension(fileName), raw.Template!.Id);
        Assert.False(string.IsNullOrWhiteSpace(raw.Template.Description));
        var ko = raw.Template.FindTranslation("ko-KR");
        Assert.NotNull(ko);
        Assert.False(string.IsNullOrWhiteSpace(ko!.Name));
        Assert.False(string.IsNullOrWhiteSpace(ko.Description));

        // 번역표의 원문은 템플릿 안에 실제로 있어야 한다 (오타 방지)
        foreach (var original in ko.Text?.Keys ?? Enumerable.Empty<string>())
            Assert.True(body.Contains(original, StringComparison.Ordinal), $"{fileName}: translation key '{original}' is not used");

        // 자리표시자는 아는 종류·이름만
        foreach (Match m in Regex.Matches(body, @"\$\{(\w+):([^}]+)\}"))
        {
            var kind = m.Groups[1].Value;
            var name = m.Groups[2].Value;
            Assert.True(kind is "folder" or "app" or "serial" or "machine", $"{fileName}: unknown placeholder {m.Value}");
            if (kind == "app")
                Assert.True(KnownApps.Find(name) != null, $"{fileName}: unknown app {name}");
        }

        // 타입 키는 Basics 에 있는 것만
        var (widgetKeys, dataSourceKeys) = KnownTypeKeys();
        foreach (var dataSource in raw.DataSources ?? [])
            Assert.True(dataSourceKeys.Contains(dataSource.Type), $"{fileName}: unknown data source type {dataSource.Type}");
        foreach (var widget in raw.Projects.SelectMany(p => p.Workflows).SelectMany(w => w.Widgets))
            Assert.True(widgetKeys.Contains(widget.Type), $"{fileName}: unknown widget type {widget.Type}");

        // 위치를 준 위젯은 격자 안에서 겹치지 않는다
        foreach (var workflow in raw.Projects.SelectMany(p => p.Workflows))
        {
            var columns = workflow.Columns ?? LayoutManifestConverter.DefaultColumns;
            var taken = new HashSet<(int, int)>();
            foreach (var widget in workflow.Widgets.Where(w => w.Column != null && w.Row != null))
            {
                Assert.NotNull(widget.Width);
                Assert.NotNull(widget.Height);
                Assert.True(widget.Column + widget.Width <= columns, $"{fileName}: {widget.Title ?? widget.Type} is outside the grid");
                for (int x = widget.Column!.Value; x < widget.Column.Value + widget.Width!.Value; x++)
                    for (int y = widget.Row!.Value; y < widget.Row.Value + widget.Height!.Value; y++)
                        Assert.True(taken.Add((x, y)), $"{fileName}: {widget.Title ?? widget.Type} overlaps at {x},{y}");
            }
        }

        // 아무것도 없는 PC 와 다 있는 PC 모두에서 읽힌다
        foreach (var language in new[] { "en-US", "ko-KR" })
        {
            var empty = new List<LayoutDiagnostic>();
            var bare = LayoutManifestSerializer.Read(text, LayoutManifestFormat.Yaml, empty, new LayoutTemplateOptions(new FakeEnvironment(), language));
            Assert.NotNull(bare);
            Assert.DoesNotContain(empty, d => d.Severity == LayoutDiagnosticSeverity.Error);
            Assert.DoesNotContain(bare!.Projects.SelectMany(p => p.Workflows).SelectMany(w => w.Widgets), w => w.Requires != null);
            Assert.DoesNotContain("${", LayoutManifestSerializer.Write(bare, LayoutManifestFormat.Json));
        }
    }
}
