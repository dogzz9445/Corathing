using System.IO;
using System.Runtime.InteropServices;
using System.Text;

using Corathing.Contracts.Services;
using Corathing.Contracts.Utils.Manifests;

using Microsoft.Extensions.DependencyInjection;

namespace Corathing.Organizer.WPF.Services;

/// <summary>
/// AI/스킬/스크립트가 GUI 없이 대시보드 구성을 다룰 수 있게 하는 명령줄 진입점.
///
///   Corathing.Organizer.WPF.exe --export-widget-catalog catalog.yaml      (.json 이면 JSON)
///   Corathing.Organizer.WPF.exe --export-layout-schema corathing-layout.schema.json
///   Corathing.Organizer.WPF.exe --export-layout layout.yaml
///   Corathing.Organizer.WPF.exe --validate-layout layout.yaml              (배치 미리보기 출력)
///   Corathing.Organizer.WPF.exe --import-layout layout.yaml [--mode replace|merge]
///
/// 템플릿(<c>template:</c> 블록이 있는 매니페스트, 예: 앱 옆 Templates 폴더의 파일)도 그대로 넣을 수 있다.
/// 자리표시자는 이 PC 값으로, 글자는 앱 언어로 채워진다.
///
/// 파일 경로 대신 '-' 를 주면 표준 입력/출력을 쓴다 (출력은 YAML). 임시 파일 없이 파이프로 주고받을 수 있다.
///
/// 종료 코드: 0 성공, 1 매니페스트 오류(진단 출력), 2 사용법 오류, 3 앱이 실행 중이라 import 불가, 4 예기치 못한 오류.
/// 진단은 표준 출력에 "error: projects[0].workflows[1].widgets[2].type: ..." 형식으로 한 줄씩 나온다.
/// 설계 배경: docs/whitepaper.md 7장
/// </summary>
public sealed class LayoutCommandLine
{
    public const int ExitOk = 0;
    public const int ExitManifestErrors = 1;
    public const int ExitUsage = 2;
    public const int ExitAppRunning = 3;
    public const int ExitUnexpected = 4;

    private enum Command { None, ExportCatalog, ExportSchema, ExportLayout, ValidateLayout, ImportLayout }

    private const string StdStream = "-";

    private readonly Command _command;
    private readonly string? _path;
    private readonly LayoutImportMode _mode = LayoutImportMode.Replace;
    private readonly string? _usageError;

    private LayoutCommandLine(string[] args)
    {
        for (int i = 0; i < args.Length; i++)
        {
            var arg = args[i].ToLowerInvariant();
            Command command = arg switch
            {
                "--export-widget-catalog" => Command.ExportCatalog,
                "--export-layout-schema" => Command.ExportSchema,
                "--export-layout" => Command.ExportLayout,
                "--validate-layout" => Command.ValidateLayout,
                "--import-layout" => Command.ImportLayout,
                _ => Command.None,
            };

            if (command != Command.None)
            {
                if (_command != Command.None)
                {
                    _usageError = "only one layout command can be used at a time.";
                    return;
                }
                _command = command;
                if (i + 1 >= args.Length || args[i + 1].StartsWith("--"))
                {
                    _usageError = $"{args[i]} needs a file path (or '-' for standard input/output).";
                    return;
                }
                _path = args[++i];
            }
            else if (arg == "--mode")
            {
                if (i + 1 >= args.Length || !Enum.TryParse(args[i + 1], ignoreCase: true, out _mode))
                {
                    _usageError = "--mode must be 'replace' or 'merge'.";
                    return;
                }
                i++;
            }
        }
    }

    public static LayoutCommandLine Parse(string[] args) => new(args ?? Array.Empty<string>());

    /// <summary>레이아웃 명령이 들어왔으면 true. 이 경우 앱은 창을 띄우지 않고 <see cref="RunAsync"/> 결과로 종료해야 한다.</summary>
    public bool IsLayoutCommand => _command != Command.None || _usageError != null;

    /// <summary>상태 파일을 쓰는 명령이면 true (다른 인스턴스가 실행 중이면 안 됨).</summary>
    public bool WritesState => _command == Command.ImportLayout;

    public async Task<int> RunAsync(IServiceProvider services)
    {
        AttachToParentConsole();
        try
        {
            if (_usageError != null)
            {
                Console.Error.WriteLine($"error: {_usageError}");
                PrintUsage();
                return ExitUsage;
            }

            var packageService = services.GetRequiredService<IPackageService>();
            var appStateService = services.GetRequiredService<IAppStateService>();
            var registry = new WidgetTypeRegistry(packageService.GetAvailableWidgets());
            var dataSources = new DataSourceTypeRegistry(packageService.GetAvailableDataSources());
            var converter = new LayoutManifestConverter(
                registry,
                dataSources,
                assembly => packageService.GetPackageReferenceState(assembly));

            switch (_command)
            {
                case Command.ExportCatalog:
                    await WriteOutputAsync("widget catalog", WidgetCatalog.Write(registry, dataSources, OutputFormat()));
                    return ExitOk;

                case Command.ExportSchema:
                    await WriteOutputAsync("layout schema", LayoutSchema.ToJson(registry, dataSources));
                    return ExitOk;

                case Command.ExportLayout:
                {
                    var diagnostics = new List<LayoutDiagnostic>();
                    var manifest = converter.ToManifest(appStateService.GetAppDashboardState(), diagnostics);
                    // 같은 폴더에 --export-layout-schema 로 만든 스키마가 있으면 에디터가 쓰도록 연결한다.
                    string? schema = null;
                    if (_path != StdStream)
                    {
                        var folder = Path.GetDirectoryName(Path.GetFullPath(_path!)) ?? "";
                        if (File.Exists(Path.Combine(folder, LayoutSchema.SchemaFileName)))
                            schema = "./" + LayoutSchema.SchemaFileName;
                    }
                    Print(diagnostics, toError: _path == StdStream);
                    await WriteOutputAsync("layout", LayoutManifestSerializer.Write(manifest, OutputFormat(), schema));
                    return ExitOk;
                }

                case Command.ValidateLayout:
                case Command.ImportLayout:
                {
                    if (_path != StdStream && !File.Exists(_path))
                    {
                        Console.Error.WriteLine($"error: file not found: {_path}");
                        return ExitUsage;
                    }

                    var content = _path == StdStream
                        ? await Console.In.ReadToEndAsync()
                        : await File.ReadAllTextAsync(_path!, Encoding.UTF8);
                    var diagnostics = new List<LayoutDiagnostic>();
                    // 템플릿(template: 블록이 있는 매니페스트)이면 이 PC 값과 앱 언어로 채워서 읽는다.
                    var templateOptions = services.GetRequiredService<LayoutTemplateService>().CreateTemplateOptions();
                    var manifest = LayoutManifestSerializer.Read(content, LayoutManifestSerializer.DetectFormat(_path, content), diagnostics, templateOptions);
                    if (manifest == null)
                    {
                        Print(diagnostics);
                        return ExitManifestErrors;
                    }

                    var result = converter.ToState(manifest);
                    result.Diagnostics.InsertRange(0, diagnostics);
                    Print(result.Diagnostics);
                    if (result.HasErrors)
                        return ExitManifestErrors;

                    var summary = $"{result.Projects.Count} project(s), {result.Workflows.Count} workflow(s), {result.Widgets.Count} widget(s), {result.DataSources.Count} data source(s)";
                    if (_command == Command.ValidateLayout)
                    {
                        Console.WriteLine($"valid: {summary}");
                        Console.WriteLine();
                        Console.Write(LayoutPreview.Render(result));
                        return ExitOk;
                    }

                    var backup = await appStateService.BackupStateFileAsync();
                    result.ApplyTo(appStateService.GetAppDashboardState(), _mode);
                    await appStateService.FlushAsync();
                    Console.WriteLine($"imported ({_mode.ToString().ToLowerInvariant()}): {summary}");
                    if (backup != null)
                        Console.WriteLine($"backup: {backup}");
                    return ExitOk;
                }
            }

            return ExitUsage;
        }
        catch (Exception e)
        {
            Console.Error.WriteLine($"error: {e.Message}");
            return ExitUnexpected;
        }
        finally
        {
            Console.Out.Flush();
            Console.Error.Flush();
        }
    }

    /// <summary>명령 실행 전(서비스 구성, 상태 읽기, 위젯 로드 …)에 난 예외를 표준 오류로 알린다. 종료 코드는 호출자가 정한다.</summary>
    public static void ReportUnexpected(Exception exception)
    {
        AttachToParentConsole();
        Console.Error.WriteLine($"error: {exception}");
        Console.Error.Flush();
    }

    public static void ReportAppRunning()
    {
        AttachToParentConsole();
        Console.Error.WriteLine("error: Corathing is running. Close it before --import-layout (it would overwrite the imported layout on exit).");
        Console.Error.Flush();
    }

    /// <summary>파일 확장자로 포맷 결정. '-' 나 확장자 없음은 YAML (AI/사람이 읽기 쉽고 토큰이 적다).</summary>
    private LayoutManifestFormat OutputFormat()
        => _path == StdStream ? LayoutManifestFormat.Yaml : LayoutManifestSerializer.DetectFormat(_path, "");

    private async Task WriteOutputAsync(string what, string content)
    {
        if (_path == StdStream)
        {
            Console.Out.Write(content);
            return;
        }
        await File.WriteAllTextAsync(_path!, content, new UTF8Encoding(false));
        Console.WriteLine($"exported {what}: {Path.GetFullPath(_path!)}");
    }

    private static void Print(IEnumerable<LayoutDiagnostic> diagnostics, bool toError = false)
    {
        // 표준 출력으로 문서를 내보낼 때는 진단이 문서에 섞이지 않게 표준 오류로 보낸다.
        var writer = toError ? Console.Error : Console.Out;
        foreach (var diagnostic in diagnostics)
            writer.WriteLine(diagnostic.ToString());
    }

    private static void PrintUsage()
    {
        Console.Error.WriteLine("""
            usage:
              --export-widget-catalog <catalog.yaml|catalog.json|->
              --export-layout-schema <corathing-layout.schema.json|->
              --export-layout <layout.yaml|layout.json|->
              --validate-layout <layout.yaml|layout.json|->
              --import-layout <layout.yaml|layout.json|-> [--mode replace|merge]
            '-' reads standard input / writes YAML to standard output.
            """);
    }

    #region Console (WinExe 는 콘솔이 없으므로 실행한 터미널에 붙는다)

    private const int AttachParentProcess = -1;

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool AttachConsole(int processId);

    private static bool _attached;

    private static void AttachToParentConsole()
    {
        if (_attached)
            return;
        _attached = true;

        // 이미 출력이 리다이렉트(파이프/파일)된 경우엔 그대로 쓴다.
        if (Console.IsOutputRedirected)
            return;

        if (AttachConsole(AttachParentProcess))
        {
            Console.SetOut(new StreamWriter(Console.OpenStandardOutput(), new UTF8Encoding(false)) { AutoFlush = true });
            Console.SetError(new StreamWriter(Console.OpenStandardError(), new UTF8Encoding(false)) { AutoFlush = true });
        }
    }

    #endregion
}
