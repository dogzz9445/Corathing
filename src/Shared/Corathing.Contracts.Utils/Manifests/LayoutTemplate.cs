using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace Corathing.Contracts.Utils.Manifests;

/// <summary>
/// 매니페스트의 <c>template:</c> 블록. 이 블록이 있는 매니페스트가 "템플릿"이다.
/// 템플릿은 갤러리에 이름과 설명으로 나오고, 적용할 때 <see cref="LayoutTemplateInstantiator"/> 가
/// 자리표시자(<c>${folder:documents}</c>, <c>${app:vscode}</c> …)를 이 PC 값으로 채우고 글자를 앱 언어로 바꾼다.
/// 설계 배경: docs/whitepaper.md 7장 "템플릿".
/// </summary>
public sealed class LayoutTemplateInfo
{
    /// <summary>템플릿 id (파일이 달라도 같은 id 면 사용자 폴더 쪽이 이긴다). 영문 소문자·숫자·<c>-</c>.</summary>
    public string? Id { get; set; }

    /// <summary>갤러리에 보일 이름 (기본 언어 = 영어).</summary>
    public string? Name { get; set; }

    public string? Description { get; set; }

    /// <summary>갤러리 묶음 이름 (예: "Everyday", "Devices"). 자유 글자.</summary>
    public string? Category { get; set; }

    /// <summary>갤러리 정렬 순서 (작을수록 앞). 생략하면 맨 뒤.</summary>
    public int? Order { get; set; }

    /// <summary>
    /// 언어별 번역. 키는 문화권 이름("ko-KR") 또는 언어 두 글자("ko").
    /// <see cref="LayoutTemplateTranslation.Text"/> 의 글자는 템플릿 안의 이름·제목·라벨과 통째로 같을 때만 바뀐다.
    /// </summary>
    public Dictionary<string, LayoutTemplateTranslation>? Translations { get; set; }

    public LayoutTemplateTranslation? FindTranslation(string? language)
    {
        if (string.IsNullOrEmpty(language) || Translations == null || Translations.Count == 0)
            return null;

        foreach (var (key, value) in Translations)
        {
            if (string.Equals(key, language, StringComparison.OrdinalIgnoreCase))
                return value;
        }

        var twoLetter = language.Split('-', '_')[0];
        foreach (var (key, value) in Translations)
        {
            if (string.Equals(key.Split('-', '_')[0], twoLetter, StringComparison.OrdinalIgnoreCase))
                return value;
        }
        return null;
    }

    public string? GetName(string? language)
        => FindTranslation(language)?.Name ?? Name ?? Id;

    public string? GetDescription(string? language)
        => FindTranslation(language)?.Description ?? Description;

    public string? GetCategory(string? language)
        => FindTranslation(language)?.Category ?? Category;
}

public sealed class LayoutTemplateTranslation
{
    public string? Name { get; set; }

    public string? Description { get; set; }

    public string? Category { get; set; }

    /// <summary>원문 → 번역. 프로젝트·워크플로·위젯·데이터소스 이름과 옵션의 글자 값 중 원문과 통째로 같은 것만 바뀐다.</summary>
    public Dictionary<string, string>? Text { get; set; }
}

/// <summary>템플릿의 자리표시자를 이 PC 의 값으로 바꾸는 쪽. 값이 없으면(앱이 안 깔림, 포트 없음 …) false.</summary>
public interface ITemplateEnvironment
{
    bool TryResolve(string kind, string name, out string value);
}

/// <summary>템플릿을 적용할 때 쓰는 환경과 언어.</summary>
public sealed record LayoutTemplateOptions(ITemplateEnvironment Environment, string? Language);

/// <summary>
/// 템플릿 → 일반 매니페스트. 매니페스트에 <c>template:</c> 블록이 있을 때만 동작한다
/// (일반 매니페스트의 <c>${</c> 는 명령줄 인자 같은 진짜 글자일 수 있으므로 건드리지 않는다).
///
/// 규칙
/// - 글자 안의 <c>${kind:name}</c> 를 환경 값으로 바꾼다. <c>$${</c> 는 글자 그대로의 <c>${</c>.
/// - 값을 못 찾은 자리표시자가 든 글자는 통째로 빠진다: 목록의 항목이면 그 항목이, 속성이면 그 속성이 (위젯 기본값으로 돌아감).
/// - 위젯의 <c>requires: [app:vscode, …]</c> 중 하나라도 값이 없으면 그 위젯이 빠진다.
/// - 언어 번역(<see cref="LayoutTemplateTranslation.Text"/>)은 원문과 통째로 같은 글자에만 적용한다.
///   타입·키·id·포인트·액션 이름, 액션 인자·장치 명령, "@key" 참조는 번역하지 않는다.
/// 빠진 것은 경고 진단으로 남긴다.
/// </summary>
public static partial class LayoutTemplateInstantiator
{
    /// <summary>
    /// 번역하지 않는 속성과 그 아래 전부. 식별자(바뀌면 참조가 깨짐)와 장치·프로그램에 그대로 가는 값
    /// (액션 인자, 장치 명령, OBS 입력 이름).
    /// </summary>
    private static readonly HashSet<string> IdentifierProperties = new(StringComparer.OrdinalIgnoreCase)
    {
        "apiVersion", "type", "key", "id", "point", "action", "logPoints", "requires", "background", "tags",
        "arguments", "set", "query", "read", "input",
    };

    [GeneratedRegex(@"(?<!\$)\$\{([A-Za-z]+):([^}\s]+)\}")]
    private static partial Regex PlaceholderRegex();

    public static void Instantiate(JsonObject root, LayoutTemplateOptions options, List<LayoutDiagnostic> diagnostics)
    {
        ArgumentNullException.ThrowIfNull(root);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(diagnostics);

        var templateNode = root["template"];
        if (templateNode is not JsonObject)
            return;

        Dictionary<string, string>? text = null;
        try
        {
            var info = templateNode.Deserialize<LayoutTemplateInfo>(LayoutManifestConverter.JsonOptions);
            text = info?.FindTranslation(options.Language)?.Text;
        }
        catch (JsonException)
        {
            // 형식 오류는 매니페스트를 읽을 때 정확한 위치와 함께 나온다.
        }

        RemoveWidgetsWithMissingRequirements(root, options.Environment, diagnostics);

        foreach (var (name, child) in root.ToList())
        {
            if (name is "template" or "apiVersion")
                continue;
            var replaced = Visit(child, name, name, options.Environment, text, diagnostics, out var remove);
            if (remove)
                root.Remove(name);
            else if (!ReferenceEquals(replaced, child))
                root[name] = replaced;
        }
    }

    private static void RemoveWidgetsWithMissingRequirements(JsonObject root, ITemplateEnvironment environment, List<LayoutDiagnostic> diagnostics)
    {
        if (root["projects"] is not JsonArray projects)
            return;

        for (int p = 0; p < projects.Count; p++)
        {
            if (projects[p]?["workflows"] is not JsonArray workflows)
                continue;
            for (int w = 0; w < workflows.Count; w++)
            {
                if (workflows[w]?["widgets"] is not JsonArray widgets)
                    continue;
                for (int i = widgets.Count - 1; i >= 0; i--)
                {
                    if (widgets[i] is not JsonObject widget || widget["requires"] is not JsonArray requires)
                        continue;

                    var missing = requires
                        .Select(r => r is JsonValue v && v.TryGetValue<string>(out var s) ? s : null)
                        .Where(r => r != null && !TryResolveReference(r, environment, out _))
                        .ToList();
                    if (missing.Count > 0)
                    {
                        diagnostics.Add(new(LayoutDiagnosticSeverity.Warning,
                            $"projects[{p}].workflows[{w}].widgets[{i}]",
                            $"left out: {string.Join(", ", missing)} not found on this PC."));
                        widgets.RemoveAt(i);
                    }
                    else
                    {
                        widget.Remove("requires");
                    }
                }
            }
        }
    }

    /// <summary>"app:vscode" 같은 참조(중괄호 없음)를 푼다.</summary>
    private static bool TryResolveReference(string? reference, ITemplateEnvironment environment, out string value)
    {
        value = "";
        var colon = reference?.IndexOf(':') ?? -1;
        if (reference == null || colon <= 0 || colon == reference.Length - 1)
            return false;
        return environment.TryResolve(reference[..colon], reference[(colon + 1)..], out value);
    }

    private static JsonNode? Visit(
        JsonNode? node,
        string path,
        string? propertyName,
        ITemplateEnvironment environment,
        Dictionary<string, string>? text,
        List<LayoutDiagnostic> diagnostics,
        out bool remove)
    {
        remove = false;
        switch (node)
        {
            case JsonObject obj:
                foreach (var (name, child) in obj.ToList())
                {
                    var childText = IdentifierProperties.Contains(name) ? null : text;
                    var replaced = Visit(child, $"{path}.{name}", name, environment, childText, diagnostics, out var removeChild);
                    if (removeChild)
                        obj.Remove(name);
                    else if (!ReferenceEquals(replaced, child))
                        obj[name] = replaced;
                }
                return obj;

            case JsonArray array:
                for (int i = array.Count - 1; i >= 0; i--)
                {
                    var child = array[i];
                    var replaced = Visit(child, $"{path}[{i}]", propertyName, environment, text, diagnostics, out var removeChild);
                    if (removeChild)
                        array.RemoveAt(i);
                    else if (!ReferenceEquals(replaced, child))
                        array[i] = replaced;
                }
                return array;

            case JsonValue value when value.TryGetValue<string>(out var s):
                var resolved = ResolveText(s, environment, out var missing);
                if (missing != null)
                {
                    diagnostics.Add(new(LayoutDiagnosticSeverity.Warning, path, $"left out: {missing} not found on this PC."));
                    remove = true;
                    return node;
                }
                if (text != null && propertyName != null && !IdentifierProperties.Contains(propertyName)
                    && !resolved.StartsWith('@') && text.TryGetValue(resolved, out var translated))
                {
                    resolved = translated;
                }
                return resolved == s ? node : JsonValue.Create(resolved);

            default:
                return node;
        }
    }

    /// <summary>글자 안의 자리표시자를 푼다. 못 푼 게 있으면 <paramref name="missing"/> 에 첫 번째를 돌려준다.</summary>
    public static string ResolveText(string value, ITemplateEnvironment environment, out string? missing)
    {
        string? firstMissing = null;
        var result = PlaceholderRegex().Replace(value, match =>
        {
            if (environment.TryResolve(match.Groups[1].Value, match.Groups[2].Value, out var resolved))
                return resolved;
            firstMissing ??= $"{match.Groups[1].Value}:{match.Groups[2].Value}";
            return match.Value;
        });
        missing = firstMissing;
        return result.Replace("$${", "${");
    }
}

/// <summary>
/// 실제 PC 를 보고 자리표시자를 푸는 환경. 파일 시스템과 환경 변수 접근은 주입할 수 있다 (테스트용).
///
/// 지원하는 자리표시자
/// - <c>${folder:home|documents|downloads|desktop|pictures|music|videos|repos}</c> — 있는 폴더만.
///   repos 는 흔한 소스 폴더(source\repos, C:\src …) 중 처음 있는 것.
/// - <c>${app:id}</c> — <see cref="KnownApps"/> 에 적힌 설치 위치 중 처음 있는 실행 파일.
/// - <c>${serial:first}</c> — 이 PC 의 첫 시리얼 포트 (이름 순).
/// - <c>${machine:name}</c> — PC 이름.
/// </summary>
public sealed class TemplateEnvironment : ITemplateEnvironment
{
    private readonly Func<string, bool> _fileExists;
    private readonly Func<string, bool> _directoryExists;
    private readonly Func<string, string> _expand;
    private readonly Func<Environment.SpecialFolder, string> _specialFolder;
    private readonly Func<IEnumerable<string>> _serialPorts;
    private readonly string _machineName;

    public TemplateEnvironment(
        Func<IEnumerable<string>>? serialPorts = null,
        Func<string, bool>? fileExists = null,
        Func<string, bool>? directoryExists = null,
        Func<string, string>? expandEnvironmentVariables = null,
        Func<Environment.SpecialFolder, string>? specialFolder = null,
        string? machineName = null)
    {
        _serialPorts = serialPorts ?? (() => Array.Empty<string>());
        _fileExists = fileExists ?? File.Exists;
        _directoryExists = directoryExists ?? Directory.Exists;
        _expand = expandEnvironmentVariables ?? Environment.ExpandEnvironmentVariables;
        _specialFolder = specialFolder ?? Environment.GetFolderPath;
        _machineName = machineName ?? Environment.MachineName;
    }

    public bool TryResolve(string kind, string name, out string value)
    {
        value = "";
        string? found = kind.ToLowerInvariant() switch
        {
            "folder" => Folder(name.ToLowerInvariant()),
            "app" => KnownApps.Find(name) is { } app
                ? app.Candidates.Select(_expand).FirstOrDefault(p => !p.Contains('%') && _fileExists(p))
                : null,
            "serial" => name.Equals("first", StringComparison.OrdinalIgnoreCase)
                ? _serialPorts().Order(StringComparer.OrdinalIgnoreCase).FirstOrDefault()
                : null,
            "machine" => name.Equals("name", StringComparison.OrdinalIgnoreCase) ? _machineName : null,
            _ => null,
        };
        if (string.IsNullOrEmpty(found))
            return false;
        value = found;
        return true;
    }

    private string? Folder(string name)
    {
        var home = _specialFolder(Environment.SpecialFolder.UserProfile);
        IEnumerable<string> candidates = name switch
        {
            "home" => [home],
            "documents" => [_specialFolder(Environment.SpecialFolder.MyDocuments)],
            "downloads" => [Path.Combine(home, "Downloads")],
            "desktop" => [_specialFolder(Environment.SpecialFolder.DesktopDirectory)],
            "pictures" => [_specialFolder(Environment.SpecialFolder.MyPictures)],
            "music" => [_specialFolder(Environment.SpecialFolder.MyMusic)],
            "videos" => [_specialFolder(Environment.SpecialFolder.MyVideos)],
            "repos" =>
            [
                Path.Combine(home, "source", "repos"),
                Path.Combine(home, "repos"),
                Path.Combine(home, "Projects"),
                Path.Combine(home, "dev"),
                @"C:\src",
                @"C:\dev",
            ],
            _ => [],
        };
        return candidates.FirstOrDefault(p => !string.IsNullOrEmpty(p) && _directoryExists(p));
    }
}

/// <summary>템플릿의 <c>${app:id}</c> 가 찾아보는 흔한 Windows 앱과 설치 위치. 새 앱은 여기 추가한다.</summary>
public static class KnownApps
{
    public sealed record App(string Id, string Name, IReadOnlyList<string> Candidates);

    public static IReadOnlyList<App> All { get; } =
    [
        new("vscode", "Visual Studio Code",
        [
            @"%LOCALAPPDATA%\Programs\Microsoft VS Code\Code.exe",
            @"%ProgramFiles%\Microsoft VS Code\Code.exe",
        ]),
        new("visualstudio", "Visual Studio",
        [
            @"%ProgramFiles%\Microsoft Visual Studio\18\Enterprise\Common7\IDE\devenv.exe",
            @"%ProgramFiles%\Microsoft Visual Studio\18\Professional\Common7\IDE\devenv.exe",
            @"%ProgramFiles%\Microsoft Visual Studio\18\Community\Common7\IDE\devenv.exe",
            @"%ProgramFiles%\Microsoft Visual Studio\2022\Enterprise\Common7\IDE\devenv.exe",
            @"%ProgramFiles%\Microsoft Visual Studio\2022\Professional\Common7\IDE\devenv.exe",
            @"%ProgramFiles%\Microsoft Visual Studio\2022\Community\Common7\IDE\devenv.exe",
        ]),
        new("terminal", "Windows Terminal", [@"%LOCALAPPDATA%\Microsoft\WindowsApps\wt.exe"]),
        new("powershell", "PowerShell",
        [
            @"%ProgramFiles%\PowerShell\7\pwsh.exe",
            @"%WINDIR%\System32\WindowsPowerShell\v1.0\powershell.exe",
        ]),
        new("gitbash", "Git Bash", [@"%ProgramFiles%\Git\git-bash.exe"]),
        new("notepad", "Notepad", [@"%WINDIR%\System32\notepad.exe"]),
        new("calculator", "Calculator", [@"%WINDIR%\System32\calc.exe"]),
        new("explorer", "File Explorer", [@"%WINDIR%\explorer.exe"]),
        new("taskmanager", "Task Manager", [@"%WINDIR%\System32\Taskmgr.exe"]),
        new("devicemanager", "Device Manager", [@"%WINDIR%\System32\devmgmt.msc"]),
        new("edge", "Microsoft Edge",
        [
            @"%ProgramFiles(x86)%\Microsoft\Edge\Application\msedge.exe",
            @"%ProgramFiles%\Microsoft\Edge\Application\msedge.exe",
        ]),
        new("chrome", "Google Chrome",
        [
            @"%ProgramFiles%\Google\Chrome\Application\chrome.exe",
            @"%ProgramFiles(x86)%\Google\Chrome\Application\chrome.exe",
            @"%LOCALAPPDATA%\Google\Chrome\Application\chrome.exe",
        ]),
        new("firefox", "Firefox",
        [
            @"%ProgramFiles%\Mozilla Firefox\firefox.exe",
            @"%ProgramFiles(x86)%\Mozilla Firefox\firefox.exe",
        ]),
        new("obs", "OBS Studio", [@"%ProgramFiles%\obs-studio\bin\64bit\obs64.exe"]),
        new("arduino", "Arduino IDE",
        [
            @"%LOCALAPPDATA%\Programs\Arduino IDE\Arduino IDE.exe",
            @"%ProgramFiles%\Arduino IDE\Arduino IDE.exe",
        ]),
        new("putty", "PuTTY", [@"%ProgramFiles%\PuTTY\putty.exe"]),
        new("slack", "Slack", [@"%LOCALAPPDATA%\slack\slack.exe"]),
        new("zoom", "Zoom",
        [
            @"%APPDATA%\Zoom\bin\Zoom.exe",
            @"%ProgramFiles%\Zoom\bin\Zoom.exe",
        ]),
        new("teams", "Microsoft Teams", [@"%LOCALAPPDATA%\Microsoft\WindowsApps\ms-teams.exe"]),
        new("spotify", "Spotify", [@"%APPDATA%\Spotify\Spotify.exe"]),
    ];

    public static App? Find(string id)
        => All.FirstOrDefault(a => a.Id.Equals(id, StringComparison.OrdinalIgnoreCase));
}
