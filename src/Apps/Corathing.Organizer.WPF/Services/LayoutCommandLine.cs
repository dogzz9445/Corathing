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
///   Corathing.Organizer.WPF.exe --export-widget-catalog catalog.json
///   Corathing.Organizer.WPF.exe --export-layout layout.yaml
///   Corathing.Organizer.WPF.exe --validate-layout layout.yaml
///   Corathing.Organizer.WPF.exe --import-layout layout.yaml [--mode replace|merge]
///
/// 종료 코드: 0 성공, 1 매니페스트 오류(진단 출력), 2 사용법 오류, 3 앱이 실행 중이라 import 불가, 4 예기치 못한 오류.
/// 진단은 표준 출력에 "error: projects[0].workflows[1].widgets[2].type: ..." 형식으로 한 줄씩 나온다.
/// 설계: docs/design/ai-layout-manifest.md
/// </summary>
public sealed class LayoutCommandLine
{
    public const int ExitOk = 0;
    public const int ExitManifestErrors = 1;
    public const int ExitUsage = 2;
    public const int ExitAppRunning = 3;
    public const int ExitUnexpected = 4;

    private enum Command { None, ExportCatalog, ExportLayout, ValidateLayout, ImportLayout }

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
                    _usageError = $"{args[i]} needs a file path.";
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
            var converter = new LayoutManifestConverter(
                registry,
                info => packageService.GetPackageReferenceState(info.WidgetContextType.Assembly));

            switch (_command)
            {
                case Command.ExportCatalog:
                    await File.WriteAllTextAsync(_path!, WidgetCatalog.ToJson(registry), Encoding.UTF8);
                    Console.WriteLine($"exported widget catalog: {Path.GetFullPath(_path!)}");
                    return ExitOk;

                case Command.ExportLayout:
                {
                    var diagnostics = new List<LayoutDiagnostic>();
                    var manifest = converter.ToManifest(appStateService.GetAppDashboardState(), diagnostics);
                    var format = LayoutManifestSerializer.DetectFormat(_path, "");
                    await File.WriteAllTextAsync(_path!, LayoutManifestSerializer.Write(manifest, format), Encoding.UTF8);
                    Print(diagnostics);
                    Console.WriteLine($"exported layout: {Path.GetFullPath(_path!)}");
                    return ExitOk;
                }

                case Command.ValidateLayout:
                case Command.ImportLayout:
                {
                    if (!File.Exists(_path))
                    {
                        Console.Error.WriteLine($"error: file not found: {_path}");
                        return ExitUsage;
                    }

                    var content = await File.ReadAllTextAsync(_path!, Encoding.UTF8);
                    var diagnostics = new List<LayoutDiagnostic>();
                    var manifest = LayoutManifestSerializer.Read(content, LayoutManifestSerializer.DetectFormat(_path, content), diagnostics);
                    if (manifest == null)
                    {
                        Print(diagnostics);
                        return ExitManifestErrors;
                    }

                    var result = converter.ToState(manifest);
                    Print(result.Diagnostics);
                    if (result.HasErrors)
                        return ExitManifestErrors;

                    var summary = $"{result.Projects.Count} project(s), {result.Workflows.Count} workflow(s), {result.Widgets.Count} widget(s)";
                    if (_command == Command.ValidateLayout)
                    {
                        Console.WriteLine($"valid: {summary}");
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

    public static void ReportAppRunning()
    {
        AttachToParentConsole();
        Console.Error.WriteLine("error: Corathing is running. Close it before --import-layout (it would overwrite the imported layout on exit).");
        Console.Error.Flush();
    }

    private static void Print(IEnumerable<LayoutDiagnostic> diagnostics)
    {
        foreach (var diagnostic in diagnostics)
            Console.WriteLine(diagnostic.ToString());
    }

    private static void PrintUsage()
    {
        Console.Error.WriteLine("""
            usage:
              --export-widget-catalog <catalog.json>
              --export-layout <layout.yaml|layout.json>
              --validate-layout <layout.yaml|layout.json>
              --import-layout <layout.yaml|layout.json> [--mode replace|merge]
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
