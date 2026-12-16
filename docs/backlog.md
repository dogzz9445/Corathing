# 백로그

할 일, 아이디어, 발견한 문제, 알려진 제약을 한곳에 모은다. 어떻게 동작하는지는 코드가 기준이고, 왜 그렇게 만들었는지는 [백서](whitepaper.md)에 있다.

**쓰는 규칙**

- 항목은 **추가만** 한다. 해당 섹션 맨 아래에 `(추가 YYYY-MM-DD)` 를 붙여 넣는다.
- 끝난 항목은 지우지 않는다. `[x]` 로 바꾸고 `(완료 YYYY-MM-DD, 커밋)` 을 붙인다. 백서에 남길 결정이 있으면 백서도 같이 고친다.
- 하지 않기로 한 항목은 지우지 않는다. `~~취소선~~` 과 `(취소 YYYY-MM-DD: 이유)` 를 남긴다.
- 코드를 읽다 동작이 이상한 걸 찾으면 바로 고치지 못해도 "발견한 문제"에 적는다.
- 섹션 사이로 옮길 때(아이디어 → 지금 할 일)는 원래 자리에 `→ 지금 할 일로 옮김` 을 남긴다.

---

## 버전 목표

큰 방향만 적는다. 세부 작업은 아래 섹션에 있다.

- **1.0 안정화 (현재)** — 개인 사용으로 안정적으로 돌아가는 위젯 대시보드.
  "지금 할 일" 전부, 위젯 간 메시징, 설정 화면 안정화, 단위 테스트와 CI, GitHub Release 자동화(구현됨).
- **2.0 확장** — "내 것"에서 "공유 가능한 것"으로.
  NavigationService 기반 위젯 팝업/모달, 설정 파일 불러오기/저장, 게스트 모드(설정 암호화), 자동 패키지 로드(폴더 감시),
  위젯 확장(ChatGPT/소켓/파이썬/차트/동영상 등), 토스트·테마 등 편의 기능.
- **3.0 커뮤니티 / 배포** — 써드파티 위젯 생태계.
  `Corathing.Contracts` API 확정(SemVer), NuGet 패키지 구성 스펙, 위젯 패키지 저장소(공식/커뮤니티 피드),
  패키지 관리 UI(검색·설치·업데이트·제거), 홈페이지/문서 사이트/NuGet.org 배포, 게스트 모드 배포 방식.

---

## 지금 할 일

위에서 아래 순서로 한다.

### 1. 위젯 간 메시지 전달

- [ ] `DataSourceContext.OnMessage` 구현 — 위젯 → 데이터소스 → 위젯 브로드캐스트
- [ ] `WidgetContext.OnMessage` 구현 — 위젯 간 직접 메시지
- [ ] 메시지 스키마 정의 (Contracts/Messages/)
- [ ] 샘플: Opener 위젯이 ExecutableApp 데이터소스 변경을 받아 UI 갱신
- [x] 실시간 데이터소스 계약을 Contracts 로 일반화 — 구독(참조 카운트), 최근 값, 이력, 공통 값 모양(시각·값·단위). 지금은 `SystemMetricsDataSourceContext` 가 자체 `Subscribe` 로 같은 일을 한다. 두 번째 실시간 데이터소스(지표 데이터소스)를 만들 때 공통 부분을 뽑는다 (추가 2026-12-16, 완료 2026-12-16, b4da2e0)
  - 계측만이 아니라 조작도 하도록 포인트(읽기) + 액션(쓰기·명령) 모델로 했다 (백서 D-20)
- [ ] 쓰기가 있는 첫 데이터소스 — 토글/설정값처럼 액션으로 포인트를 바꾸는 것 (예: 사용자 변수, 소켓 송신, 시리얼). 지금 액션은 `refresh` 뿐이다 (추가 2026-12-16)
- [ ] 카탈로그에 실시간 데이터소스의 포인트·액션 id 노출 — 지금은 클래스 주석에만 있어 AI 가 코드를 읽어야 하고, 검증기도 id 를 확인하지 않는다. 정적 포인트는 속성으로 선언하고 동적 포인트(드라이브 등)는 패턴으로 (추가 2026-12-16)
- [ ] 위젯 간 직접 메시지(`WidgetContext.OnMessage`)가 여전히 필요한지 다시 보기 — 데이터소스 액션으로 대부분 대신할 수 있다 (추가 2026-12-16)

### 2. 설정 화면 안정화

- [ ] 대시보드 `TabControl` 의 Add 버튼 재구현 — Placeholder 스타일 + 클릭 처리
- [ ] 설정에서 TypeName 대신 **Generator Key** 사용
  - [ ] `[AssemblyCoraPackageIconAttribute]` 추가
  - [ ] `CoraWidgetGenerator` / `CoraDataSourceGenerator` 가 Key 를 패키지에서 읽도록 변경
- [ ] `ArgumentCastNullException` 추가 (Contracts)

### 3. State / Context 수명주기 정리

- [ ] `ProjectContext`, `WorkflowContext` 생성 메소드 추가
- [x] `WidgetState.CloneAsNew()` 추가, `CloneWorkflow`/`CloneProject` 가 위젯까지 복사 (완료 2026-12-16, 54b240b)
- [ ] `WidgetContext.Update` 에서 AppState 직접 업데이트 제거 → `WidgetState` 만 갱신
- [ ] `IAppStateService` 가 상태 변경을 감지해서 저장하도록 재배선

### 4. NavigationService 통합

- [ ] `Usa.Smart.Navigation` 기반 `INavigationService` 구현
- [ ] 설정 화면 breadcrumb 을 `NavigationDialogService` 에서 분리
- [ ] 위젯에서 모달/팝업을 띄울 수 있는 API 제공

### 5. 품질

- [x] 단위 테스트 프로젝트 추가 (`tests/Corathing.Contracts.Utils.Tests`, xUnit v3 + Microsoft.Testing.Platform) (완료 2026-12-16, 8d5f690)
- [x] CI 에 `dotnet test` 단계 추가 (완료 2026-12-16, 8d5f690)
- [ ] 핵심 서비스(`AppStateService`, `PackageService`, `DataSourceService`) 테스트 커버
- [ ] Windows 에서 확인: 네온 테마 화면, 위젯 복사, 재시작 후 데이터소스(할 일 목록) 유지, Monaco 위젯이 남은 상태 파일로 시작, 레이아웃 명령줄 출력과 표준 입력 (추가 2026-12-16)
- [ ] Windows 에서 확인: 시스템 리소스 위젯 — 값이 작업 관리자와 비슷한지, 그래프, 설정 창을 닫은 뒤 측정이 멈추는지, 워크플로우 탭을 바꿀 때 Unloaded 가 오는지 (추가 2026-12-16)

### 6. AI 레이아웃 매니페스트

- [x] 매니페스트(YAML/JSON) ⇄ 내부 상태 변환, 카탈로그, 명령줄 (완료 2026-12-16, 8d5f690)
- [x] 매니페스트에서 데이터소스 선언 + `@key` 참조 (완료 2026-12-16, b17b9e4)
- [x] 매니페스트 전체 JSON Schema (`--export-layout-schema`), YAML 카탈로그, 표준 입출력(`-`), 배치 미리보기 (완료 2026-12-16, b17b9e4)
- [ ] 실행 중 레이아웃 적용 (단일 인스턴스 파이프로 reload 요청) — AI 루프에서 남은 가장 큰 마찰
- [ ] `[EntryCoraWidget]` 에 명시적 안정 key (클래스 이름을 바꾸면 매니페스트 타입 키도 바뀌는 문제)
- [ ] 앱 UI 에 레이아웃 내보내기/가져오기 메뉴 (같은 변환기 재사용)
- [ ] MCP 서버로 노출: `list_widgets` / `get_layout` / `validate_layout` / `apply_layout`
- [ ] 위젯에 딸린 데이터소스(`IsDependentOnWidget`)를 매니페스트에서 다루기

---

## 발견한 문제 / 알려진 제약

코드를 읽다 찾은 것. 고치면 `[x]` 로 바꾸고 커밋을 남긴다.

- [x] 데이터소스가 재시작 후 복원되지 않음 — 저장만 되고 컨텍스트로 되살리는 코드가 없어 매번 빈 데이터소스를 새로 만들었다 (완료 2026-12-16, fdd5ad6)
- [x] 상태 파일에 로드되지 않은 위젯 타입이 있으면 시작할 때 죽음 (완료 2026-12-16, 07f53ac)
- [x] 위젯 플러그인 DLL 이 앱 출력/게시 폴더로 복사되지 않음 (`Private=false`), 단독 Release publish 실패 (완료 2026-12-16, 1cfa179)
- [ ] `StorageService.GetAppDataPath` 는 `UseCustomConfiguration` 플래그를 보지 않고 `CustomConfigurationFilename` 만 있으면 쓴다. `GetAppPackagePath` 는 플래그를 본다. 둘이 다르게 동작한다 (추가 2026-12-16)
- [ ] `AppStateService.GetAppDashboardState()` 는 상태를 읽기 전에 부르면 `ArgumentNullException` 을 던진다 (코드에 FIXME) (추가 2026-12-16)
- [ ] `AppStateService` 의 `Update*`/`Remove*` 가 `async void` — 저장 실패가 호출자에게 전달되지 않는다 (추가 2026-12-16)
- [ ] 단일 인스턴스 판정이 프로세스 이름 기준 — 이름이 같은 다른 실행 파일(다른 폴더의 빌드 등)도 "실행 중"으로 본다 (추가 2026-12-16)
- [ ] WebQuery 위젯이 빈 스텁 — 화면과 옵션 등록(`customSettingsType`)이 없다 (추가 2026-12-16)
- [ ] 레이아웃 import 는 앱을 닫아야 한다 — 앱이 종료할 때 메모리 상태로 파일을 덮어쓰기 때문 (추가 2026-12-16)
- [ ] `AppData/Current/cora-organizer-settings_test.json` 을 참조하는 코드가 없다. 남길지 결정 필요 (추가 2026-12-16)
- [ ] `Sockets`, `PythonEnvironments`, `DotNetEnvironments`, `Prints` 데이터소스는 파일 하나짜리 껍데기이고 쓰는 위젯이 없다. 위젯을 만들지, 취소하고 지울지 결정 필요 (추가 2026-12-16)
- [ ] 레이아웃 매니페스트로 `Metric` 데이터소스(`kind: Command`)를 넣으면 가져온 뒤 그 명령이 주기적으로 실행된다. 믿을 수 없는 매니페스트를 가져오면 위험. 가져오기 전 명령 목록을 경고로 보여주는 방법 필요 (추가 2026-12-16)
- [ ] `DataSourceSelector<기반 타입>` 의 설정 버튼은 고른 데이터소스의 타입(없으면 지표)으로만 연다. 다른 종류의 실시간 데이터소스를 새로 만들려면 종류를 고르는 화면이 필요 (추가 2026-12-16)
- [ ] 위젯에 화면 표시/숨김 수명주기가 없다. `OnDestroy` 는 위젯을 삭제할 때만 불리고, 설정 창의 미리보기용 임시 위젯은 아예 Destroy 되지 않는다. 시스템 리소스 위젯은 뷰의 Loaded/Unloaded 로 구독을 붙였다 뗀다 (추가 2026-12-16)

---

## 위젯 아이디어

### 개발 / 스크립팅

- [ ] **Python 위젯** — 임베디드 파이썬 인터프리터, REPL + 스크립트 실행
- [ ] **C# 위젯** — Roslyn 기반 스크립트 실행
- [ ] **VSCode 위젯** — VSCode 임베딩 또는 원격 연결
- [ ] ~~**Monaco 위젯 확장** — 언어 서버 연동, 파일 저장~~ (취소 2026-12-16: Monaco 코드 에디터 위젯 자체를 제거, 07f53ac)

### 시스템 모니터링 (Windows)

- [ ] **하드웨어 모니터링** — CPU/GPU/RAM/온도 (LibreHardwareMonitor)
- [ ] **시스템 정보** — OS, 사용자, 네트워크 인터페이스
- [ ] **프로세스 모니터링** — 실행 중 프로세스 목록 + kill
- [ ] **서비스 모니터링** — Windows 서비스 상태/시작/중지
- [ ] **이벤트 로그 모니터링** — Windows Event Log 조회
- [ ] **로그 파일 모니터링** — tail -f, grep, highlight
- [x] **시스템 리소스 위젯** — CPU/메모리/디스크 용량/네트워크 속도 + 최근 추이 그래프. 측정은 공유 데이터소스(`SystemMetrics`) 하나가 맡는다. 패키지·관리자 권한 없이 Win32 API 만 사용 (추가 2026-12-16, 완료 2026-12-16, 82e862d)
  - 하드웨어 모니터링 중 온도·GPU 는 남음 (LibreHardwareMonitor, 관리자 권한 필요할 수 있음)
  - 디스크 읽기/쓰기 속도(활동률)는 남음 — 지금은 용량만

### 통신 / 데이터

- [ ] **소켓 위젯** — TCP/UDP 클라이언트/서버
- [ ] **시리얼포트 위젯** — COM 포트 송수신
- [ ] **PLC 위젯** — Modbus / Siemens S7 등 산업 프로토콜
- [ ] **챗GPT 위젯** — OpenAI API 연동 대화창
  - 특정 회사 API 에 묶지 말고 제공자를 설정에서 고르는 LLM 대화 위젯으로 (추가 2026-12-16)
- [ ] **차트 위젯** — 실시간 데이터 시각화 (LiveCharts2 / OxyPlot)

### 모니터링 공통 (추가 2026-12-16)

Grafana 처럼 "데이터소스 하나 → 표시 위젯 여러 개" 로 쓰는 것들. 차트·상태 위젯(아래)과 짝.

- [x] **지표 데이터소스** — URL 을 주기적으로 호출하거나 명령을 실행해서 결과(JSON 경로 등)에서 값 하나를 뽑음 (완료 2026-12-16, b4da2e0)
- [x] **값 타일 위젯** — 큰 숫자 + 단위, 기준값을 넘으면 색 변경 (완료 2026-12-16, b4da2e0)
- [x] **액션 버튼 위젯** — 실시간 데이터소스의 액션 실행. 아래 "버튼 위젯" 의 첫 구현 (추가 2026-12-16, 완료 2026-12-16, b4da2e0)
- [ ] **URL 헬스체크** — 상태 위젯 + 지표 데이터소스 조합으로

### 개발 도구 (추가 2026-12-16)

- [ ] **Git 저장소 상태 위젯** — 브랜치, 커밋 안 한 변경, ahead/behind, 최근 커밋
- [ ] **GitHub PR/CI 상태 위젯**

### 작업공간 (추가 2026-12-16)

- [ ] **폴더 / 최근 파일 위젯** — 폴더 고정, 안의 파일 바로 열기. 쓰는 위젯이 없는 `FileStorages` 데이터소스 활용
- [ ] **클립보드 기록 / 스니펫 위젯** — 자주 쓰는 문구 클릭 복사

### UI / 입력

- [ ] **Windows 위젯** — Windows 11 위젯 시스템 연동
- [ ] **버튼 위젯** — 커스텀 액션 바인딩
- [ ] **토글 위젯** — ON/OFF 상태
- [ ] **상태 위젯** — 2-state / 3-state 램프
- [ ] **텍스트 위젯** — 정적 라벨
- [ ] **이미지 위젯** — 로컬/웹 이미지 뷰어
- [ ] **아이콘 위젯** — 아이콘 + 클릭 액션
- [ ] **파일 드랍 위젯** — 드래그&드롭으로 파일 처리

### 미디어

- [ ] **동영상 위젯** — 로컬/스트리밍 재생
- [ ] **YT-DLP 위젯** — yt-dlp 래퍼

### 기타

- [ ] **노드 에디터 위젯** — 노드 기반 시각 프로그래밍

---

## 편의 기능 아이디어

### 위젯 자체

- [ ] 위젯 크기 프리셋 (S/M/L 빠른 리사이즈)
- [ ] 위젯 배경색 변경 (상태와 매니페스트의 `background` 는 있음, 설정 UI 가 없음)
- [ ] 커스텀 아이콘 추가
- [ ] 프로그램 아이콘 자동 읽어오기 (`.exe` → icon extract)
- [ ] 위젯 `AssemblyName` 을 패키지 정보로 분리

### UI

- [x] 네온 테마 추가, 기본값으로 (완료 2026-12-15, d3e9c12)
- [ ] 핑크 테마 추가
- [ ] 토스트 메시지 (현재 Snackbar 외에)
- [ ] 크기 자동 변경 아이콘 컨트롤
- [ ] 설정 화면의 비활성화된 placeholder 콤보박스 구현 (추가 2026-12-16)

### 배포 / 보안

- [ ] 시크릿 서비스 기반 설정 암호화
- [ ] 빌드/배포 가이드 문서화
- [ ] Services / Widgets / DataContext 개발자 문서
- [ ] WAP/MSIX 스토어 배포가 필요해지면 별도 워크플로우로 (추가 2026-12-16, 예전 로드맵에서 옮김)

### 사이트 / 커뮤니티

- [ ] 프로젝트 웹사이트
- [ ] GitHub Pages 문서 사이트
- [ ] NuGet 패키지 배포
- [ ] Community Standup

---

## 완료 기록

예전 todo.md 의 Done 목록. 이후 완료된 항목은 각 섹션에서 `[x]` 로 남는다.

- [x] Dashboard host / Widget host 구현
- [x] Localization / Theme 서비스
- [x] WidgetContext / DataSourceContext
- [x] DLL / NuGet 패키지 로드
- [x] 열기 위젯 (파일/폴더/링크)
- [x] Avalonia 레거시 참조 제거 (2026-04)
- [x] .NET 10 + CI/CD 단순화 (2026-04)
- [x] Localization Designer.cs → 수동 wrapper 전환 (2026-04)
- [x] 문서 정리: todo/roadmap/milestones → backlog.md, 주요요소/설계 문서 → whitepaper.md (완료 2026-12-16)
