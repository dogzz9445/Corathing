using System.Text.Json.Nodes;
using System.Text.Json.Serialization;

namespace Corathing.Contracts.Utils.Manifests;

/// <summary>
/// 사람/AI 가 직접 작성하는 대시보드 레이아웃 선언 파일 (YAML 또는 JSON).
///
/// 내부 저장 포맷(cora-organizer-settings.json)은 Project/Workflow/Widget 이 평평한 목록 +
/// Guid 상호참조 구조라서 손으로/AI 로 쓰기 어렵다. 매니페스트는 그 위의 "작성용 뷰" 로,
/// - 중첩 구조 (project → workflow → widget)
/// - Guid 불필요 (id 는 선택, 있으면 유지)
/// - 위젯 타입은 짧은 키("Opener") 사용, 위치/크기 생략 시 자동 배치
/// - 위젯 옵션은 카탈로그의 JSON Schema 를 따르는 자유 객체
/// 로 구성되며 <see cref="LayoutManifestConverter"/> 가 내부 상태와 양방향 변환한다.
/// 자세한 설계는 docs/design/ai-layout-manifest.md 참고.
/// </summary>
public sealed class LayoutManifest
{
    public const string CurrentApiVersion = "corathing.layout/v1";

    /// <summary>포맷 버전. 생략 시 v1 로 간주.</summary>
    public string? ApiVersion { get; set; } = CurrentApiVersion;

    public List<ProjectManifest> Projects { get; set; } = new();
}

public sealed class ProjectManifest
{
    /// <summary>기존 프로젝트를 유지하고 싶을 때만 지정 (export 시 채워짐).</summary>
    public Guid? Id { get; set; }

    public string Name { get; set; } = "";

    /// <summary>처음 열릴 워크플로우 이름. 생략 시 첫 번째.</summary>
    public string? SelectedWorkflow { get; set; }

    public List<WorkflowManifest> Workflows { get; set; } = new();
}

public sealed class WorkflowManifest
{
    public Guid? Id { get; set; }

    public string Name { get; set; } = "";

    /// <summary>그리드 가로 칸 수 (기본 16).</summary>
    public int? Columns { get; set; }

    /// <summary>화면에 보이는 세로 칸 수 (기본 8). 위젯은 이보다 아래에 놓여도 된다(스크롤).</summary>
    public int? Rows { get; set; }

    public List<WidgetManifest> Widgets { get; set; } = new();
}

public sealed class WidgetManifest
{
    public Guid? Id { get; set; }

    /// <summary>
    /// 위젯 타입. 카탈로그의 짧은 키(예: "Opener", "ToDoList") 또는
    /// 전체 타입 이름(예: "Corathing.Widgets.Basics.Widgets.Openers.OpenerWidgetContext").
    /// </summary>
    public string Type { get; set; } = "";

    /// <summary>제목. 생략 시 위젯 기본 제목.</summary>
    public string? Title { get; set; }

    /// <summary>제목 표시 여부. 생략 시 위젯 기본값.</summary>
    public bool? ShowTitle { get; set; }

    /// <summary>왼쪽 위 칸 (0부터). column/row 둘 다 생략하면 자동 배치.</summary>
    public int? Column { get; set; }
    public int? Row { get; set; }

    /// <summary>칸 단위 크기. 생략 시 위젯 기본 크기.</summary>
    public int? Width { get; set; }
    public int? Height { get; set; }

    /// <summary>배경색 (#RRGGBB / #AARRGGBB). 지정하면 테마 기본 배경 대신 사용.</summary>
    public string? Background { get; set; }

    public string? Tags { get; set; }

    /// <summary>위젯별 옵션. 형태는 카탈로그의 optionsSchema 를 따른다.</summary>
    public JsonObject? Options { get; set; }
}

/// <summary>검증/변환 중 발견된 문제. Path 는 매니페스트 안의 위치 (예: projects[0].workflows[1].widgets[2].type).</summary>
public sealed record LayoutDiagnostic(LayoutDiagnosticSeverity Severity, string Path, string Message)
{
    public override string ToString() => $"{Severity.ToString().ToLowerInvariant()}: {Path}: {Message}";
}

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum LayoutDiagnosticSeverity
{
    Warning,
    Error,
}
