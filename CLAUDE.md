# CLAUDE.md

This file provides guidance to Claude Code (claude.ai/code) when working with code in this repository.

## 프로젝트 개요

Corathing은 Windows용 위젯 대시보드 데스크탑 애플리케이션입니다. Freeter(UI/UX)와 Grafana(대시보드 모니터링)에서 영감을 받아, 사용자가 위젯을 배치/리사이즈/설정해서 자신만의 작업공간을 구성할 수 있게 합니다. WPF가 메인 UI 프레임워크이고, 플러그인 형태로 위젯/데이터소스를 DLL 또는 NuGet 패키지에서 로드합니다.

- 메인 실행 프로젝트: [src/Apps/Corathing.Organizer.WPF](src/Apps/Corathing.Organizer.WPF/) — `WinExe`, 진입점은 [App.xaml.cs](src/Apps/Corathing.Organizer.WPF/App.xaml.cs)
- 솔루션 파일: [Corathing.sln](Corathing.sln)
- 모든 프로젝트는 `.NET 10` 타깃. 로컬 빌드에 .NET 10 SDK 필요.

## 문서 원칙 (반드시 지킬 것)

- **코드가 명세다. 설계 기준도 코드다.** 동작·필드·옵션·명령줄 인자·종료 코드 같은 정확한 값은 코드와 테스트가 기준이다. 문서에 명세를 복제하지 말고 코드 위치를 링크한다. 코드에서 뽑을 수 있는 목록(위젯/옵션 등)은 생성 명령(`--export-widget-catalog`)을 가리킨다.
- **문서와 코드가 다르면 코드가 맞다.** 문서를 고친다. 코드가 의도와 다르면(버그) 바로 고치지 못해도 백로그 "발견한 문제"에 적는다.
- **백로그 [docs/backlog.md](docs/backlog.md)** — 할 일·아이디어·발견한 문제·알려진 제약을 계속 **추가**한다. 끝난 항목은 지우지 않고 `[x]` + `(완료 날짜, 커밋)`, 하지 않기로 한 항목은 `~~취소선~~` + `(취소 날짜: 이유)`. 작업을 끝낼 때 새로 생긴 할 일과 남긴 제약을 여기 적는다.
- **백서 [docs/whitepaper.md](docs/whitepaper.md)** — 사람이 읽는 문서. 지금 코드가 왜 이렇게 생겼는지를 결정 중심으로 쓴다. 구조나 결정을 바꾸는 커밋에서 해당 장과 맨 아래 "결정 기록"(D-n)을 같이 고친다. 바뀐 결정은 지우지 않고 "대체됨(D-n)" 으로 표시하고 새 번호를 붙인다.
- 이 파일(CLAUDE.md)은 AI 작업 지침(빌드 명령, 함정, 규칙)만 담는다. 설명이 길어지면 백서로 옮긴다. `docs/history/` 는 당시 기록이라 고치지 않는다.

## 빌드 / 실행 명령

```bash
# 복원 + 빌드 (솔루션 전체)
dotnet restore Corathing.sln
dotnet build Corathing.sln -c Debug

# 메인 앱 실행
dotnet run --project src/Apps/Corathing.Organizer.WPF/Corathing.Organizer.WPF.csproj

# 특정 위젯 프로젝트만 빌드 (Organizer.WPF의 pre-build target이 자동으로 하긴 하지만 개별 확인용)
dotnet build src/Widgets/Corathing.Widgets.Basics/Corathing.Widgets.Basics.csproj

# 샘플 실행 (위젯 호스트 단독 테스트)
dotnet run --project src/Samples/Corathing.Dashboards.WPF.Sample/Corathing.Dashboards.WPF.Sample.csproj
```

```bash
# 단위 테스트 (xUnit v3, Microsoft.Testing.Platform — global.json 에서 러너 지정. net10.0 이라 리눅스에서도 실행 가능)
dotnet test --project tests/Corathing.Contracts.Utils.Tests/Corathing.Contracts.Utils.Tests.csproj
```

리눅스에서 솔루션 전체를 빌드할 때는 `-p:EnableWindowsTargeting=true` 가 필요합니다. CI([.github/workflows/ci.yml](.github/workflows/ci.yml)) 는 windows-latest 에서 restore → Debug build → test → Release publish → 게시 결과에 위젯 DLL 이 있는지 검사합니다. CD([.github/workflows/cd.yml](.github/workflows/cd.yml)) 는 `v*` 태그 푸시(또는 수동 실행) 시 self-contained zip 을 GitHub Release 로 올립니다.

## 위젯 DLL 참조 패턴 (주의)

[Corathing.Organizer.WPF.csproj](src/Apps/Corathing.Organizer.WPF/Corathing.Organizer.WPF.csproj) 는 `Corathing.Widgets.Basics` 를 **ProjectReference 가 아닌 DLL `<Reference>`** 로 참조합니다. 의도된 구조입니다 — 위젯은 플러그인이라 `PackageService.LoadDLL("Corathing.Widgets.Basics.dll")` 로 런타임에 리플렉션 로드되고, 컴파일 타임 종속을 만들고 싶지 않기 때문. 빌드 순서는 `BuildWidgetPackages` 타깃(`BeforeTargets="ResolveAssemblyReferences"`)이 Widgets.Basics 를 먼저 빌드해 `bin/$(Configuration)/net10.0-windows10.0.19041.0/` 에 DLL 을 만들고(단독 publish 를 위해 필요하면 restore 도 수행), HintPath 는 그 경로를 가리킵니다. Reference 는 `Private=false` 라서 자동 복사되지 않으므로 `CopyWidgetPackages`(빌드 후 `$(OutDir)`)와 `PublishWidgetPackages`(게시 후 `$(PublishDir)`)가 위젯 DLL 과 그 의존 파일을 복사합니다 — 이게 없으면 런타임에 `LoadDLL` 이 실패합니다. 이 관계를 깨지 않도록 주의하세요.

위젯에 **플랫폼별 런타임 구현이 있는 패키지**(`runtimes/win/...` 에 진짜 DLL 이 있는 것, 예: `System.IO.Ports`)를 추가하면 앱 csproj 에도 같은 버전으로 참조를 넣으세요. 플러그인 폴더 복사로는 기본 DLL("지원 안 함" 껍데기)이 불려 옵니다 (백서 D-24). CI 는 `System.IO.Ports.dll` 이 Windows 구현인지 검사합니다.

## 상위 아키텍처

플러그인 기반 위젯 시스템입니다. 레이어 구조는 다음과 같습니다:

```
Widgets (플러그인: Corathing.Widgets.Basics …)   ← 속성 기반 리플렉션 등록
        ▲
        │ [EntryCoraWidget] / [EntryCoraDataSource]
        │
Contracts + Contracts.Utils  ← 추상화, 상태 DTO, 제너레이터/팩토리
        ▲
        │
Dashboards (UI 중립) → Dashboards.WPF (호스트 컨트롤)
Organizer (Package/DataSource 서비스) → Organizer.WPF (DI, 뷰, 뷰모델)
```

### 핵심 흐름 — 앱 부팅 시

[App.xaml.cs](src/Apps/Corathing.Organizer.WPF/App.xaml.cs) 의 `ConfigureServices` 가 DI 컨테이너를 구성하고, 다음 순서로 초기화됩니다:

1. `IAppStateService.InitializeAsync()` — `%AppData%\Corathing` (또는 사용자 지정 경로) 하위의 `AppData/Current/cora-organizer-settings.json` 을 읽어 **Project → Workflow → Widget / DataSource** 트리를 메모리에 로드.
2. `IThemeService` — Light/Dark/Neon + Windows 11 backdrop (Mica/Acrylic) 적용. 저장된 테마가 없으면 **Neon** 이 기본값 (Neon 은 backdrop 없이 단색 배경).
3. `IPackageService.LoadDLL("Corathing.Widgets.Basics.dll")` — 리플렉션으로 `[EntryCoraWidget]`, `[EntryCoraDataSource]`, 어셈블리 레벨 `[AssemblyCoraPackage*]` 속성을 읽어 **CoraWidgetInfo / CoraDataSourceInfo / CoraPackageInfo** 사전에 등록. NuGet 동적 로드도 같은 서비스(`LoadNugetFromFile`, `LoadNugetFromWebAsync`)에서 처리.
4. `ILocalizationService.RegisterStringResourceManager(...)` — 각 어셈블리의 .resx 리소스를 등록. `LocalizationService` 는 싱글턴(`LocalizationService.Instance`)이며 [src/Shared/Corathing.Dashboards.WPF/Services/LocalizationService.cs](src/Shared/Corathing.Dashboards.WPF/Services/LocalizationService.cs) 에 위치.
5. `MainWindow` 표시.

### 위젯 / 데이터소스 수명주기 (중요)

모든 위젯은 **`WidgetContext` 추상클래스**([src/Shared/Corathing.Contracts/DataContexts/WidgetContext.cs](src/Shared/Corathing.Contracts/DataContexts/WidgetContext.cs))를 상속하고, 대응하는 직렬화 DTO인 **`WidgetState`** 를 가집니다. `CommunityToolkit.Mvvm` 기반 `ObservableObject` 패턴.

- **Context ↔ State 양방향 바인딩**: `OnCreate(state)` → `OnStateChanged(state)` → (UI 변경) → `SaveState()` → `IAppStateService.UpdateWidget()` → 디스크 JSON 반영.
- **CustomSettings 이중 동기화**: `CustomSettingsContext` ([src/Shared/Corathing.Contracts/DataContexts/CustomSettingsContext.cs](src/Shared/Corathing.Contracts/DataContexts/CustomSettingsContext.cs)) 가 `OnContextChanged()` (뷰 → DTO) 와 `OnSettingsChanged(option)` (DTO → 뷰) 두 방향 훅을 제공. 위젯별 옵션(예: `OpenerOption`, `WebPageOption`) 이 `WidgetState.CustomSettings` 에 JSON으로 직렬화됨.
- **DataSource ↔ Widget 연결**: 위젯은 필요 시 `IDataSourceService.GetOrFirstOrCreateDataSourceContext<T>()` 로 공유 DataSourceContext를 가져와 사용 (예: `OpenerWidget` ↔ `ExecutableAppDataSourceContext`, `ToDoListWidget` ↔ `ToDoDataSourceContext`). 저장된 데이터소스는 `DataSourceService` 가 처음 조회될 때 상태 파일에서 복원합니다.
- **없는 위젯 타입**: 상태 파일에 로드되지 않은 위젯 타입이 있으면 `WorkflowContext` 가 건너뜁니다 (상태는 보존).
- **메시징**: `WeakReferenceMessenger.Default` 로 상태 변경 브로드캐스트 — `WidgetStateChangedMessage`, `DataSourceStateChangedMessage`, `CustomSettingsChangedMessage`, `PackageStateChangedMessage`.

### 새 위젯 추가 방법

위치: [src/Widgets/Corathing.Widgets.Basics/Widgets/](src/Widgets/Corathing.Widgets.Basics/Widgets/) 하위에 폴더 생성.

최소 4개 파일이 필요:
1. `MyWidgetContext.cs` — `WidgetContext` 상속, `[EntryCoraWidget(...)]` + 언어별 `[EntryCoraWidgetName/Description/DefaultTitle(ApplicationLanguage.en_US, ...)]` 속성 부착. 참고 예: [OpenerWidgetContext.cs](src/Widgets/Corathing.Widgets.Basics/Widgets/Openers/OpenerWidgetContext.cs).
2. `MyWidgetOption.cs` — 직렬화 가능한 POCO.
3. `MyWidgetOptionContext.cs` — `CustomSettingsContext` 상속, 설정 UI 바인딩.
4. `MyWidget.xaml` + `.xaml.cs` — 위젯의 시각적 표현.

그 후 빌드만 하면 `PackageService.LoadDLL` 이 리플렉션으로 자동 발견. 수동 등록 코드를 추가할 필요가 없습니다. 로컬라이즈 문자열은 [Resources/BasicWidgetStringResources.resx](src/Widgets/Corathing.Widgets.Basics/Resources/BasicWidgetStringResources.resx) 에 추가.

데이터소스도 같은 패턴 — [src/Widgets/Corathing.Widgets.Basics/DataSources/](src/Widgets/Corathing.Widgets.Basics/DataSources/) 아래에 `DataSourceContext` 상속 + `[EntryCoraDataSource]` 속성.

실시간 값이나 조작이 있는 데이터소스는 `LiveDataSourceContext` 를 상속한다 (포인트 = 읽기 전용 값, 액션 = 쓰기·명령, 배경: [백서 4장](docs/whitepaper.md)).
- 값은 `Hub.SetPoints(...)` 로 선언하고 `Hub.Publish(...)` 로 낸다. 갱신은 `OnStartLive`/`OnStopLive` 사이에만. `OnDestroy` 를 덮어쓰면 `base.OnDestroy()` 를 부른다.
- 포인트·액션 id 는 클래스 XML 주석에 적는다 (카탈로그에 아직 안 나옴, 매니페스트를 쓰는 AI 가 거기서 읽음).
- 쓰기는 표준 액션 이름(`LiveActions.Set`/`Toggle`, 인자 `point`/`value`)을 쓰고, 바꿀 수 있는 포인트는 `Writable: true` 로 표시한다. 그래야 토글 같은 범용 위젯이 붙는다.
- 구독하는 위젯은 `LiveWidgetContext` 를 상속하고 뷰 생성자에서 `LiveWidgetViewAttacher.Register(this)` — `OnCreate` 에서 구독하면 설정 창 미리보기 위젯이 구독을 놓지 않는다.
- 범용 위젯의 옵션은 `[ReferenceCoraDataSourceProperty(typeof(LiveDataSourceContext))]` 로 기반 타입을 가리킨다.
- 테스트 프로젝트가 링크해서 리눅스에서 돌리는 파일이 있다 (목록: 테스트 csproj 의 `Linked\` 항목 — 시스템 지표 계산, 값 추출, 변수, 슬라이더 계산, `DataSources/Links/`, 소켓·HTTP 장치·OBS·네트워크 프로파일 데이터소스 전체). 여기에 WPF/Windows 타입을 넣지 말 것.
- 바이트 스트림으로 장치와 주고받는 데이터소스는 `LinkDataSourceContext<TOption>` 을 상속하고 연결을 여는 방법(`OpenAsync`)만 구현한다 (소켓·시리얼 참고).
- 장치 포인트 정의(`DevicePointDefinition`)와 설정 표(`DevicePointsEditor`)는 소켓·시리얼·HTTP 장치가 같이 쓴다. 바꾸면 셋 다 확인.
- 설정 묶음 목록(프로파일 등)이 있는 데이터소스는 `ILiveItemSource` 를 더 구현하고 고치는 일은 표준 액션(`apply`/`add`/`update`/`remove`/`duplicate`)으로 받는다. 리스트 위젯과 액션 버튼의 항목 선택이 그대로 붙는다 (백서 4장, D-31).
- 플러그인에서 대시보드에 위젯을 만들 때는 `CreateWidgetRequestMessage` 를 `WeakReferenceMessenger.Default` 로 보낸다 (`DashboardViewModel` 이 받는다).

### 서비스 레이어 (Organizer.WPF DI)

대부분의 서비스 인터페이스는 [src/Shared/Corathing.Contracts/Services/](src/Shared/Corathing.Contracts/Services/) 에 정의되고, WPF 구현체는 [src/Apps/Corathing.Organizer.WPF/Services/](src/Apps/Corathing.Organizer.WPF/Services/) 또는 [src/Apps/Corathing.Organizer/Services/](src/Apps/Corathing.Organizer/Services/) 에 있습니다:

| 인터페이스 | 구현 위치 | 역할 |
|---|---|---|
| `IAppStateService` | Organizer.WPF/Services/AppStateService.cs | 전체 상태 트리 로드/저장, Project/Workflow/Widget/DataSource CRUD |
| `IPackageService` | Organizer/Services/PackageService.cs | DLL/NuGet 로드, 리플렉션 기반 위젯/데이터소스 메타정보 등록 |
| `IDataSourceService` | Organizer/Services/DataSourceService.cs | DataSourceContext 생성/파기/조회 (Guid 기반) |
| `ILocalizationService` | Dashboards.WPF/Services/LocalizationService.cs (싱글턴) | 네임스페이스별 `ResourceManager` 레지스트리 + 언어 전환 이벤트 |
| `IThemeService` | Organizer.WPF/Services/ThemeService.cs | Light/Dark/**Neon(기본값)** + Mica/Acrylic 적용, ResourceDictionary 스왑. Neon 은 `Corathing.UI.WPF/Themes/Neon.xaml` + 서드파티 키를 덮어쓰는 `NeonOverlay.xaml`(`RegisterOverlay`, 가장 마지막에 병합) 로 구성 |
| `IStorageService` | Organizer.WPF/Services/StorageService.cs | 글로벌/로컬/커스텀 AppData 경로 및 엔터티별 폴더 관리 |
| `IDialogService` | Organizer.WPF/Services/DialogService.cs | Snackbar 알림 |
| `INavigationDialogService` | Organizer.WPF/Services/NavigationDialogService.cs | 설정 화면용 breadcrumb 모달 |
| `IAuthService` | Organizer.WPF/Services/AuthService.cs | JWT (Supabase stub) |
| `ISecretService` | Contracts.Utils/Secrets/DpapiSecretService.cs | 옵션의 비밀 값(`[CoraSecret]`)을 상태 파일에 쓸 때 Windows DPAPI(현재 사용자)로 감싼다. 감싸고 푸는 위치와 내보내기 처리는 `SecretOptions` (백서 D-29) |

### Server / Identity / Database (미완성)

[src/Apps/Corathing.Organizer.Server](src/Apps/Corathing.Organizer.Server/), [Corathing.Organizer.Identity](src/Apps/Corathing.Organizer.Identity/), [Corathing.Organizer.Database](src/Apps/Corathing.Organizer.Database/) 는 향후 원격 동기/인증을 위한 ASP.NET Core 서버 스켈레톤입니다. 현재는 거의 비어 있으며, README의 RSA/JWT user-secrets 지시(`dotnet user-secrets set "Jwt:PublicKey"`)는 Server 프로젝트에만 필요하고 WPF 앱 자체 실행에는 **불필요**합니다.

### 로컬라이제이션 규약

- 지원 언어: `ApplicationLanguage.en_US`, `ApplicationLanguage.ko_KR` (+ `Unknown` 폴백).
- 각 어셈블리는 자기 `.resx` 를 들고 있다가 부팅 시 `LocalizationService.RegisterStringResourceManager(namespace, ResourceManager)` 로 등록.
- XAML에서 사용: `{localization:Localization Key}` (마크업 확장, [src/Shared/Corathing.Dashboards.WPF/Bindings/LocalizationExtension.cs](src/Shared/Corathing.Dashboards.WPF/Bindings/LocalizationExtension.cs)).
- 위젯 속성에서 언어별 텍스트는 `[EntryCoraWidgetName(ApplicationLanguage.ko_KR, "열기")]` 형태로 선언.
- `.resx` 접근자 클래스([BasicWidgetStringResources.cs](src/Widgets/Corathing.Widgets.Basics/Resources/BasicWidgetStringResources.cs), [CorathingOrganizerLocalizationStringResources.cs](src/Apps/Corathing.Organizer.WPF/Resources/CorathingOrganizerLocalizationStringResources.cs)) 는 **수동 작성된 얇은 wrapper** 입니다. 과거에 쓰던 `PublicResXFileCodeGenerator` + `*.Designer.cs` 자동 생성은 사용하지 않습니다. `.resx` 에 키를 추가해도 wrapper 는 바뀌지 않으므로 `git update-index --assume-unchanged` 같은 관습도 필요 없습니다.

### AI/스킬용 레이아웃 매니페스트

대시보드 구성은 내부 JSON 을 직접 고치지 말고 레이아웃 매니페스트(`corathing.layout/v1`, YAML/JSON)로 다룹니다. 설계 배경: [백서 7장](docs/whitepaper.md), 스킬: [.claude/skills/corathing-layout/SKILL.md](.claude/skills/corathing-layout/SKILL.md), 예제(테스트가 읽음): [docs/examples/developer-dashboard.yaml](docs/examples/developer-dashboard.yaml).

- 내부 저장 파일은 JSON 그대로 두고, YAML 은 작성용(매니페스트·카탈로그) 기본 포맷으로 씁니다 (백서 D-8, D-9).
- 코드: [src/Shared/Corathing.Contracts.Utils/Manifests/](src/Shared/Corathing.Contracts.Utils/Manifests/) — `LayoutManifestConverter`(매니페스트 ⇄ 상태, 검증·자동 배치·데이터소스 `@key`·진단), `LayoutManifestSerializer`(YAML/JSON), `WidgetCatalog`(위젯·데이터소스·옵션 JSON Schema), `LayoutSchema`(매니페스트 전체 JSON Schema), `LayoutPreview`(배치 글자 격자), `WidgetTypeRegistry`/`DataSourceTypeRegistry`(짧은 타입 키).
- 명령줄: `Corathing.Organizer.WPF.exe --export-widget-catalog|--export-layout-schema|--export-layout|--validate-layout|--import-layout <file|-> [--mode replace|merge]` ([LayoutCommandLine.cs](src/Apps/Corathing.Organizer.WPF/Services/LayoutCommandLine.cs)). 창 없이 실행 후 종료. `-` 는 표준 입출력.
- 위젯 옵션은 public 속성으로 두고, 데이터소스 Guid 옵션에는 `[ReferenceCoraDataSourceProperty]` 를 붙이세요 (카탈로그에 노출되고 `@key` 참조·타입 검사가 됨).
- 템플릿 = 매니페스트 + `template:` 블록 ([LayoutTemplate.cs](src/Shared/Corathing.Contracts.Utils/Manifests/LayoutTemplate.cs), 배경: 백서 7장·D-27). 기본 템플릿은 [src/Apps/Corathing.Organizer.WPF/Templates/](src/Apps/Corathing.Organizer.WPF/Templates/) — 파일 이름 = `template.id`, 한국어 번역(`translations.ko`) 필수. 이 PC 에 따라 달라지는 값은 `${folder:…}`/`${app:…}`/`${serial:first}` 로 쓰고, 없으면 쓸모없는 위젯에는 `requires` 를 단다. 새 앱 자리표시자는 `KnownApps` 에 추가. 테스트(`BundledTemplateTests`)가 형식을, CI 가 게시본 `--validate-layout` 으로 진짜 타입을 검사한다.
- 위젯 옵션 이름이나 타입 키를 바꾸면 기본 템플릿도 같이 고친다 (CI 템플릿 검증이 깨진다).

### 상태 영속화

- 파일: `AppData\Current\cora-organizer-settings.json`. 폴더는 `appsettings.json` 의 `Corathing:Organizer` 가 정함 — 기본은 실행 폴더(`UseAppPathConfiguration: true`), `UseGlobalConfiguration` 이면 `%APPDATA%\Corathing\`. 기준: `StorageService.GetAppDataPath`.
- JSON 스키마: `{ Preferences, Packages, Dashboards: { Projects, Workflows, Widgets, DataSources } }`.
- `AppStateService` 가 메모리 캐시를 유지하고 변경 즉시 저장한다. 저장 중 들어온 변경은 끝난 뒤 한 번 더 저장(`PendingWriteAppState`). `FlushAsync` 로 저장 완료를 기다릴 수 있다.
- 최초 실행 상태 파일은 [AppData/Current/cora-organizer-settings.json](src/Apps/Corathing.Organizer.WPF/AppData/Current/cora-organizer-settings.json) 에 포함되어 출력 폴더에 복사됨. 여기의 `Preferences.ShowTemplateGallery: true` 때문에 첫 실행에 템플릿 갤러리가 뜬다 (열면 false 로 저장).

## 로드맵 / 미완성 항목

상세와 순서는 [docs/backlog.md](docs/backlog.md) 참고. 요약:

- `DataSourceContext.OnMessage` / `WidgetContext.OnMessage` 구현 — 위젯 간 메시지 전달.
- `NavigationService` (Usa.Smart.Navigation 기반) 통합.
- 대시보드 `TabControl` 의 Add 버튼 재구현.
- 위젯 크기 프리셋, 배경색 변경, 커스텀 아이콘.
- 커스텀 설정 파일 로드, 게스트 모드, 자동 패키지 로드.
- 핵심 서비스 단위 테스트 커버 (테스트 프로젝트와 CI `dotnet test` 단계는 추가됨).

## 추가 참고

- 구조와 설계 결정: [docs/whitepaper.md](docs/whitepaper.md) (백서)
- 할 일·아이디어·발견한 문제: [docs/backlog.md](docs/backlog.md)
- 기여 가이드: [CONTRIBUTE.md](CONTRIBUTE.md)
- 버전: [Directory.Build.props](Directory.Build.props) 의 `VersionPrefix` (현재 `0.1.0`). 릴리스는 CD 가 태그(`v0.1.0`)로 덮어쓴다 (백서 D-30)
