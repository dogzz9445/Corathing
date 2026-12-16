# AI 가 구성할 수 있는 대시보드 — 레이아웃 매니페스트 설계

> 상태: v1 구현됨 (2026-12). 코드: [src/Shared/Corathing.Contracts.Utils/Manifests/](../../src/Shared/Corathing.Contracts.Utils/Manifests/),
> 명령줄: [LayoutCommandLine.cs](../../src/Apps/Corathing.Organizer.WPF/Services/LayoutCommandLine.cs),
> 스킬: [.claude/skills/corathing-layout/SKILL.md](../../.claude/skills/corathing-layout/SKILL.md),
> 테스트: [tests/Corathing.Contracts.Utils.Tests](../../tests/Corathing.Contracts.Utils.Tests/)

## 1. 목표

"개발용 대시보드 만들어줘. 왼쪽에 할 일, 가운데 GitHub 알림, 오른쪽에 자주 여는 폴더" 같은 요청을
AI(또는 Claude 스킬)가 받아서 **사람 손을 거치지 않고** Corathing 대시보드로 만들 수 있어야 한다.
이미 만든 대시보드를 AI 가 읽고 고치는 것(“타이머 위젯 하나 추가해줘”)도 같은 경로로 된다.

## 2. 지금 저장 포맷이 AI 에게 어려운 이유

`cora-organizer-settings.json` 은 앱 내부 캐시를 그대로 덤프한 구조다.

```json
"Dashboards": {
  "Projects":  [{ "Id": "926c…", "WorkflowIds": ["acbb…"], … }],
  "Workflows": [{ "Id": "acbb…", "WidgetIds": ["1d9d…"], … }],
  "Widgets":   [{ "Id": "1d9d…", "CoreSettings": { "TypeName": "Corathing.Widgets.Basics.Widgets.Openers.OpenerWidgetContext", "ColumnIndex": 0, … },
                  "PackageReference": { … }, "CustomSettings": { "OpenerType": 2, … } }]
}
```

| 문제 | 왜 AI 에게 어려운가 |
|---|---|
| 평평한 목록 + Guid 상호참조 | Guid 를 새로 만들고 세 목록을 일관되게 맞춰야 한다. 하나만 틀려도 로드 시 예외. |
| 위젯 타입 = CLR 전체 이름 | 어떤 위젯이 있는지 알 방법이 없고, 이름이 길고 틀리기 쉽다. |
| `CustomSettings` 가 타입 없는 객체 | 옵션에 무엇을 넣을 수 있는지 스키마가 없다. enum 은 숫자(`"OpenerType": 2`)로 저장된다. |
| 위치를 전부 직접 계산 | 겹치지 않게 칸을 배치하는 계산을 AI 가 해야 한다. |
| 검증 수단 없음 | 잘못 쓰면 앱이 시작할 때 터진다. 무엇이 틀렸는지 알려주지 않는다. |

## 3. 설계: 저장 포맷은 그대로, 그 위에 "작성용 뷰" 두 개를 둔다

```
        ┌────────────────────────── AI / 스킬 / 사람 ──────────────────────────┐
        │                                                                     │
   (읽기) │ widget-catalog.json        layout.yaml  ⇄  (validate / import / export) │
        └─────────┬──────────────────────────┬──────────────────────────────────┘
                  │ 계약(어떤 위젯·옵션·크기)     │ 작성용 뷰
          WidgetCatalog.Build()      LayoutManifestConverter (진단 포함)
                  │                          │
                  └──── ICoraWidgetInfo ─────┤
                         (PackageService)    ▼
                                cora-organizer-settings.json   ← 기존 내부 포맷 (변경 없음)
```

1. **내부 저장 포맷** — 바꾸지 않는다. 앱/위젯 코드에 영향 없음, 마이그레이션 없음.
2. **레이아웃 매니페스트** (`corathing.layout/v1`, YAML 또는 JSON) — 사람·AI 가 쓰는 선언형 문서.
   내부 포맷과 **양방향** 변환된다(export → 수정 → import).
3. **위젯 카탈로그** (`corathing.catalog/v1`, JSON) — 지금 로드된 위젯 패키지에서 리플렉션으로 생성하는 계약서.
   위젯 플러그인이 늘어나면 카탈로그도 자동으로 늘어나므로 스킬이 위젯 목록을 하드코딩하지 않는다.

변환기·카탈로그는 UI 와 무관한 `Corathing.Contracts.Utils`(net10.0)에 있어서 리눅스에서도 단위 테스트된다.

## 4. 매니페스트 v1 스키마

예제: [examples/developer-dashboard.yaml](examples/developer-dashboard.yaml)

```yaml
apiVersion: corathing.layout/v1      # 생략 가능
projects:
  - name: Development                # 필수
    id: <guid>                       # 선택. export 시 채워짐. 있으면 그 Id 유지
    selectedWorkflow: Daily          # 선택. 처음 열릴 워크플로우 이름 (기본: 첫 번째)
    workflows:
      - name: Daily                  # 필수
        id: <guid>                   # 선택
        columns: 16                  # 선택. 가로 칸 수 (기본 16, 1..64)
        rows: 8                      # 선택. 보이는 세로 칸 수 (기본 8). 넘치면 스크롤 + 경고
        widgets:
          - type: WebPage            # 필수. 카탈로그의 type (짧은 키) 또는 CLR 전체 이름
            id: <guid>               # 선택
            title: GitHub            # 선택. 기본: 위젯 기본 제목
            showTitle: true          # 선택. 기본: 위젯 기본값
            column: 4                # 선택. 0부터. column/row 는 둘 다 주거나 둘 다 생략(자동 배치)
            row: 0
            width: 8                 # 선택. 칸 단위. 기본: 위젯 기본 크기. min/max 는 카탈로그 참고
            height: 6
            background: "#1A0E0C1F"  # 선택. #RRGGBB / #AARRGGBB. 생략하면 테마 배경
            tags: "dev"              # 선택
            options:                 # 선택. 카탈로그 optionsSchema 를 따름. 생략하면 위젯 기본 옵션
              url: https://github.com/notifications
              independentTheme: Dark # enum 은 이름(대소문자 무관). 숫자도 받음
```

### 변환 규칙

| 항목 | 규칙 |
|---|---|
| 이름 규칙 | 모든 키는 camelCase. 읽을 때는 대소문자 무관. **모르는 키는 오류** (오타를 조용히 무시하지 않기 위해) |
| 위젯 타입 | 짧은 키 = 컨텍스트 클래스 이름에서 `WidgetContext`/`WidgetViewModel`/`Context`/`ViewModel` 접미사 제거 (`OpenerWidgetContext` → `Opener`). 다른 패키지와 겹치면 전체 이름 필요. 오타면 편집 거리로 "Did you mean" 제안 |
| 자동 배치 | 위치를 준 위젯을 먼저 놓고(겹침 검사), 나머지를 매니페스트 순서대로 위→아래, 왼→오른쪽 첫 빈자리에 둔다 |
| 옵션 | 위젯의 옵션 POCO 로 역직렬화(camelCase, enum 문자열). 생략한 필드는 POCO 기본값. 내부 저장은 기존과 같은 포맷(PascalCase, enum 숫자)이라 위젯 코드 수정 불필요 |
| Id | 생략하면 새 Guid. 주면 유지(중복은 오류). export 한 파일을 다시 import 하면 같은 Id 가 유지된다 |
| 데이터소스 | v1 은 선언하지 않는다. `dataSourceReferences` 에 나온 옵션(예: `toDoDataSourceId`)은 기존 Guid 를 그대로 쓰거나 생략한다. 생략하면 위젯이 기존 동작대로 첫 데이터소스를 쓰거나 새로 만든다 |
| import 모드 | `replace`(기본): 프로젝트·워크플로우·위젯 전체 교체, 데이터소스는 유지. `merge`: 프로젝트 추가, 같은 Id 의 프로젝트만 하위 트리째 교체 |

## 5. 진단 — AI 가 스스로 고칠 수 있는 오류 메시지

모든 문제를 예외 대신 한 번에 모아서 **매니페스트 안의 경로**와 함께 돌려준다.

```
error: projects[0].workflows[0].widgets[0].type: unknown widget type 'Lnk'. Did you mean 'Link'? Known types: Link, Note
error: projects[0].workflows[0].widgets[2]: overlaps another widget at column 2, row 1.
error: projects[0].workflows[0].widgets[3]: widget does not fit horizontally: column 6 + width 4 > columns 8.
error: projects[0].workflows[0].widgets[5].options.colour: The JSON property 'colour' could not be mapped to any .NET member …
warning: projects[0].workflows[1]: widgets use 10 rows but only 8 are visible; the rest needs scrolling.
```

오류가 하나라도 있으면 import 는 아무것도 쓰지 않는다. 경고는 적용을 막지 않는다.
AI 루프: 작성 → `--validate-layout` → 오류 줄을 보고 수정 → 오류 0 이면 `--import-layout`.

## 6. 명령줄 인터페이스 (스킬/스크립트용)

```powershell
Corathing.Organizer.WPF.exe --export-widget-catalog catalog.json
Corathing.Organizer.WPF.exe --export-layout layout.yaml            # .json 이면 JSON
Corathing.Organizer.WPF.exe --validate-layout layout.yaml
Corathing.Organizer.WPF.exe --import-layout layout.yaml --mode merge
```

| 종료 코드 | 의미 |
|---|---|
| 0 | 성공 |
| 1 | 매니페스트 오류 (진단이 표준 출력에) |
| 2 | 사용법 오류 / 파일 없음 |
| 3 | 앱이 실행 중이라 import 불가 (앱이 종료할 때 메모리 상태로 덮어쓰기 때문) |
| 4 | 예기치 못한 오류 |

- 창을 띄우지 않고 실행 후 종료한다. export/validate 는 앱이 떠 있어도 된다.
- import 전에 상태 파일을 `cora-organizer-settings.json.<시각>.bak` 으로 백업한다.
- WinExe 라서 터미널에 붙어 출력한다. 파이프로 받으면(`| Out-String`, 스크립트의 subprocess) 바로 받을 수 있다.

## 7. 왜 YAML 인가 (그리고 왜 JSON 도 같이)

| | YAML | JSON | TOML |
|---|---|---|---|
| 사람/AI 가 쓰기 | 들여쓰기 중첩, 주석, 따옴표 적음 → 짧고 실수 적음 | 쉼표·괄호 실수 잦음, 주석 없음 | 깊은 중첩 배열(`[[projects.workflows.widgets]]`)이 장황함 |
| 도구/스키마 | 라이브러리 필요(YamlDotNet) | 표준, JSON Schema 바로 사용 | 생태계 작음 |

그래서 **데이터 모델은 JSON 하나**로 정의하고(System.Text.Json 규칙 그대로), YAML 은 그 데이터 모델의 다른 표기로만 취급한다.
YAML → JSON 노드 변환 시 따옴표 없는 스칼라만 YAML 1.2 core 규칙으로 bool/숫자/null 로 해석하고, 따옴표가 있으면 항상 문자열이다
(`name: "123"` 은 문자열). 따라서 YAML 과 JSON 의 의미 차이가 없고, 카탈로그의 JSON Schema 가 두 포맷 모두에 적용된다.

## 8. 스킬 연동

[.claude/skills/corathing-layout/SKILL.md](../../.claude/skills/corathing-layout/SKILL.md) 가 위 흐름을 절차로 담는다:

1. `--export-widget-catalog` 로 쓸 수 있는 위젯·옵션 스키마를 읽는다 (하드코딩 금지).
2. 기존 구성을 고치는 요청이면 `--export-layout` 으로 현재 상태를 받아서 수정, 새로 만드는 요청이면 새 YAML 작성.
3. `--validate-layout` 이 오류 0 이 될 때까지 고친다.
4. 사용자 확인 후 앱을 닫게 하고 `--import-layout` (기존 프로젝트 보존이 필요하면 `--mode merge`).

다른 AI 도구(MCP 서버, 다른 에이전트)도 같은 세 가지 산출물(카탈로그 JSON, 매니페스트, 진단 줄)만 다루면 되므로
Claude 스킬에 묶이지 않는다.

## 9. 위젯 개발자가 지킬 것

- 옵션은 **public 속성**으로 (필드는 직렬화되지 않음 — `WebQueryOption.Urls` 가 현재 필드라 매니페스트로 설정 불가).
- 다른 데이터소스를 가리키는 Guid 옵션에는 `[ReferenceCoraDataSourceProperty(typeof(...))]` 를 붙인다 → 카탈로그 `dataSourceReferences` 에 노출.
- 옵션 POCO 의 기본값을 의미 있게 둔다 → 카탈로그 `defaultOptions` 로 나가고, 매니페스트에서 생략 가능.
- `[EntryCoraWidget]` 의 기본/최소/최대 크기를 실제와 맞춘다 → 자동 배치와 검증에 쓰인다.
- 위젯 컨텍스트 클래스 이름을 바꾸면 짧은 키도 바뀐다 (아래 v2 의 명시적 key 로 해결 예정).

## 10. 다음 단계 (v2 후보)

1. **명시적 위젯 키**: `[EntryCoraWidget(key: "basics.opener")]` — 클래스 이름 변경과 무관한 안정 키.
2. **데이터소스 선언**: 매니페스트 최상위 `dataSources: [{ key: work, type: ToDo, title: Work }]` 와
   옵션에서 `toDoDataSourceId: "@work"` 참조. 지금은 Guid 를 직접 쓰거나 생략만 가능.
3. **실행 중 적용**: 지금은 앱을 닫아야 import 가능. 단일 인스턴스 파이프(`SecondInstanceService`)에
   "reload layout" 요청을 추가하면 실행 중에도 적용 가능.
4. **매니페스트 자체의 JSON Schema** 배포 (`$schema` 로 에디터 자동완성) — 위젯 옵션 스키마를 `oneOf` 로 합성.
5. **MCP 서버**: `list_widgets` / `get_layout` / `validate_layout` / `apply_layout` 도구로 노출 → 앱 실행 중 대화형 구성.
6. 앱 UI 의 "레이아웃 내보내기/가져오기" 메뉴 (같은 변환기 재사용).
