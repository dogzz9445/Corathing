# Corathing 백서

Corathing 이 지금 코드에서 어떻게 생겼고 왜 그렇게 만들었는지를 사람이 읽을 수 있게 정리한 문서다.

## 이 문서를 읽는 법

- **코드가 명세다.** 필드 목록, 옵션, 명령줄 인자, 종료 코드처럼 정확한 값은 이 문서에 옮겨 적지 않고 코드 위치를 가리킨다.
  위젯·옵션 목록처럼 코드에서 만들 수 있는 것은 명령으로 뽑는다(`--export-widget-catalog`).
- **이 문서와 코드가 다르면 코드가 맞다.** 문서를 고친다. 코드가 의도와 다르면(버그) [백로그](backlog.md)의 "발견한 문제"에 적는다.
- 각 장은 "어떻게 동작하나"와 "왜 이렇게 했나"로 나뉜다. 결정은 맨 아래 [결정 기록](#11-결정-기록)에 번호(D-n)로 모여 있고, 본문에서 그 번호를 가리킨다.
- 할 일과 아이디어는 [백로그](backlog.md)에 있다. 이 문서는 지금 있는 것만 다룬다.

---

## 1. Corathing 은 무엇인가

Windows 용 위젯 대시보드 데스크톱 앱이다. 사용자가 위젯(할 일 목록, 웹 페이지, 파일 열기, 메모, 타이머 …)을 격자 위에 놓고
크기를 바꾸고 설정해서 자기 작업 공간을 만든다. Freeter 의 사용감과 Grafana 의 대시보드에서 영감을 받았다.

- 화면 구성: **프로젝트**(맨 위 탭) → **워크플로우**(프로젝트 안의 탭) → **위젯**(격자에 놓인 카드).
- **데이터소스**는 여러 위젯이 함께 쓰는 데이터다(예: 할 일 목록 하나를 위젯 두 개가 보여줌). 프로젝트와 무관하게 전역이다.
- 위젯과 데이터소스는 플러그인이다. 기본 제공 위젯도 별도 DLL([Corathing.Widgets.Basics](../src/Widgets/Corathing.Widgets.Basics/))에서 실행할 때 읽어 들인다.
- AI 가 대시보드를 구성할 수 있도록 YAML 레이아웃 매니페스트와 명령줄을 제공한다(7장).

### 누가 어떻게 쓰나

범용 도구다. 할 일·폴더·웹 페이지를 모아 두는 일상·업무 보드로도 쓰고, 소켓·시리얼 장치를 스위치와 슬라이더로 다루는 제어판으로도 쓴다(4장).
어느 쪽이든 대부분의 사용자는 직접 꾸미지 않고 처음 받은 구성을 그대로 쓴다. 꾸미는 데 손이 많이 가기 때문이다.
그래서 꾸미는 부담을 세 겹으로 낮춘다(D-26).

1. **완성된 템플릿.** 처음 실행하면 템플릿 갤러리가 뜨고, 그대로 쓸 만한 보드(일상, 개발자, PC 모니터, 제어판, 시리얼 터미널 …)를 고르기만 하면 된다.
2. **이 PC 로 채우기.** 템플릿의 빈칸(문서 폴더, 설치된 VS Code, 첫 시리얼 포트 …)을 적용할 때 이 PC 에서 찾아 채우고, 없는 것은 뺀다.
3. **AI.** 템플릿을 고치거나 새로 만드는 일, 장치 설명서를 읽고 장치 포인트를 쓰는 일처럼 사람에게 번거로운 일을 AI 가 매니페스트로 한다.

세 겹 모두 같은 레이아웃 매니페스트 위에 있다. 템플릿도 매니페스트 파일이고(7장 "템플릿과 갤러리"), AI 가 만든 매니페스트를 템플릿 폴더에 넣으면 갤러리에 나온다.

## 2. 구조 한눈에

```
Widgets (플러그인: Corathing.Widgets.Basics …)     ← [EntryCoraWidget] / [EntryCoraDataSource] 속성으로 발견
        ▲
Contracts            추상화(WidgetContext, DataSourceContext), 상태 DTO, 서비스 인터페이스, 속성
Contracts.Utils      생성기(위젯/데이터소스 인스턴스 만들기), 팩토리, 레이아웃 매니페스트(7장)
        ▲
Dashboards → Dashboards.WPF     격자 호스트 컨트롤(DashboardHost, WidgetHost), 드래그/리사이즈, 로컬라이제이션
UI.WPF                          테마(Light/Dark/Neon), 폰트, 스타일
Organizer → Organizer.WPF       패키지·데이터소스 서비스 / 실행 파일(DI, 화면, 상태 저장)
```

| 위치 | 무엇 |
|---|---|
| [src/Shared/](../src/Shared/) | 계약, 생성기, 대시보드 호스트, UI 테마 |
| [src/Apps/Corathing.Organizer.WPF](../src/Apps/Corathing.Organizer.WPF/) | 실행 파일. 진입점은 [App.xaml.cs](../src/Apps/Corathing.Organizer.WPF/App.xaml.cs) |
| [src/Apps/Corathing.Organizer](../src/Apps/Corathing.Organizer/) | UI 와 무관한 서비스(패키지 로드, 데이터소스 관리) |
| [src/Apps/Corathing.Organizer.Server, .Identity, .Database](../src/Apps/) | 원격 동기화/인증용 서버 뼈대. 아직 거의 비어 있고 앱 실행에 필요 없다 |
| [src/Widgets/Corathing.Widgets.Basics](../src/Widgets/Corathing.Widgets.Basics/) | 기본 위젯과 데이터소스 |
| [tests/](../tests/) | 단위 테스트 (UI 와 무관한 로직) |
| [src/Samples/](../src/Samples/) | 대시보드 호스트 단독 데모 |

모든 프로젝트는 .NET 10 이다. UI 와 무관한 라이브러리(Contracts, Contracts.Utils, Organizer)는 `net10.0` 이라 리눅스에서도 빌드·테스트된다.

## 3. 앱이 시작할 때

[App.xaml.cs](../src/Apps/Corathing.Organizer.WPF/App.xaml.cs) `OnStartup` 순서:

1. 작업 폴더를 실행 파일 폴더로 고정한다. 설정 파일, 위젯 DLL 경로가 모두 실행 폴더 기준이라, 바로가기 등으로 다른 폴더에서 실행돼도 같은 파일을 보게 하려는 것이다.
2. **레이아웃 명령**(`--export-layout` 등)이면 창 없이 동작하는 모드로 들어간다(7장). 아니면 **단일 인스턴스** 확인: 같은 이름의 프로세스가 있으면 파이프로 기존 창을 최대화하라고 알리고 종료한다.
3. DI 컨테이너를 만들고 상태 파일을 읽는다(5장).
4. 테마를 적용한다. 저장된 테마가 없으면 Neon(6장).
5. 위젯 패키지를 읽는다: `PackageService.LoadDLL("Corathing.Widgets.Basics.dll")`.
6. 레이아웃 명령이면 여기서 실행하고 종료 코드로 끝낸다.
7. 저장된 언어를 적용하고 메인 창을 띄운다.

## 4. 플러그인: 위젯과 데이터소스

### 어떻게 동작하나

- 위젯은 `WidgetContext`([Contracts/DataContexts/WidgetContext.cs](../src/Shared/Corathing.Contracts/DataContexts/WidgetContext.cs))를 상속하고 `[EntryCoraWidget]` 을 붙인다.
  이 속성에 옵션 타입, 설정 화면 타입, 기본/최소/최대 크기, 메뉴 위치가 들어 있다. 언어별 이름/설명/기본 제목은 별도 속성이다.
- 데이터소스는 `DataSourceContext`([Contracts/DataContexts/DataSourceContext.cs](../src/Shared/Corathing.Contracts/DataContexts/DataSourceContext.cs))를 상속하고 `[EntryCoraDataSource]` 를 붙인다.
- [PackageService](../src/Apps/Corathing.Organizer/Services/PackageService.cs) 가 DLL 을 읽어 모든 타입을 훑고, 속성을 정보 객체(`CoraWidgetInfo`, `CoraDataSourceInfo`)와 생성기로 등록한다. 등록 코드를 따로 쓸 필요가 없다.
- 위젯 옵션 중 다른 데이터소스를 가리키는 Guid 속성에는 `[ReferenceCoraDataSourceProperty(typeof(…))]` 를 붙인다. 레이아웃 매니페스트가 이걸 보고 `@key` 참조와 타입 검사를 한다(7장).
- 기본 위젯·데이터소스 목록은 코드가 기준이다. 사람이 볼 목록이 필요하면 `--export-widget-catalog catalog.yaml` 로 뽑는다.
  NuGet 패키지에서 읽는 경로(`LoadNugetFromFile`, `LoadNugetFromWebAsync`)도 같은 서비스에 있다.

### 왜 이렇게 했나

- 실행 파일은 위젯 DLL 을 **ProjectReference 가 아니라 DLL Reference** 로 참조한다(D-1). 컴파일할 때 위젯에 묶이지 않아야 써드파티 위젯과 같은 경로로 읽을 수 있기 때문이다.
  그 대신 빌드 순서와 파일 복사를 MSBuild 타깃이 맡는다(D-6): 컴파일 전에 위젯 프로젝트를 빌드하고, 빌드/게시 후 위젯 DLL 과 의존 파일을 출력 폴더로 복사한다.
  기준: [Corathing.Organizer.WPF.csproj](../src/Apps/Corathing.Organizer.WPF/Corathing.Organizer.WPF.csproj) 의 `BuildWidgetPackages`, `CopyWidgetPackages`, `PublishWidgetPackages`.
- 위젯과 그 설정은 MVVM(CommunityToolkit.Mvvm)으로 묶는다. 위젯 화면 값이 바뀌면 `SaveState()` → `IAppStateService.UpdateWidget()` → 파일 저장으로 흐른다.
  옵션은 `CustomSettingsContext` 가 화면 ↔ 옵션 객체 양방향을 맡는다.

### 데이터소스의 두 가지 쓰임

데이터소스는 상태 파일에 저장되고 Guid(매니페스트에서는 `@key`)로 여러 위젯이 같이 가리키는, 앱 안의 공유 객체다. 두 가지로 쓴다.

- **공유 저장소** — 데이터를 들고 있다가 위젯들이 읽고 쓴다. 예: 할 일 목록([ToDoDataSourceContext](../src/Widgets/Corathing.Widgets.Basics/DataSources/ToDos/ToDoDataSourceContext.cs)).
  데이터 모양이 데이터소스마다 달라서 위젯도 그 데이터소스 전용이다.
- **실시간 데이터소스** — [LiveDataSourceContext](../src/Shared/Corathing.Contracts/DataContexts/LiveDataSourceContext.cs) 를 상속한다.
  공통 계약([ILiveDataSource](../src/Shared/Corathing.Contracts/Live/ILiveDataSource.cs))이 있어서, 계약만 아는 위젯은 어떤 실시간 데이터소스에든 붙는다.
  - **포인트**: 이름 붙은 값(숫자/글자/참거짓, 시각, 실패 이유). 읽기 전용이고, 구독하면 바뀔 때마다 알림을 받는다. 최근 값과 이력이 남는다.
  - **액션**: 데이터소스에 시키는 일. 값을 바꾸는 일은 전부 액션이다.
    공통 이름은 [LiveActions](../src/Shared/Corathing.Contracts/Live/LiveValue.cs) 에 있다: `refresh`(지금 다시 읽기), `set`(인자 `point`, `value`), `toggle`(인자 `point`).
    포인트의 `Writable` 은 "`set`/`toggle` 로 바꿀 수 있다" 는 표시일 뿐이고, 실제 쓰기는 여전히 액션으로만 간다(D-22).
  - 구독자가 있을 때만 값을 갱신한다. 공통 동작(구독 수 세기, 최근 값·이력, 다른 스레드에서 온 값을 UI 스레드로 넘기기)은 [LiveDataHub](../src/Shared/Corathing.Contracts/Live/LiveDataHub.cs) 가 맡는다.
  - 지금 있는 것: 시스템 지표(`SystemMetrics`), 지표(`Metric`: URL 또는 명령 출력에서 값 하나), 사용자 변수(`Variables`: 직접 정한 참거짓/숫자/글자 값, `set`/`toggle` 로 바꾸고 저장됨), 소켓(`Socket`: TCP/UDP)과 시리얼 포트(`SerialPort`: COM). 둘은 바이트 스트림 연결이라 공통 기반
    [LinkDataSourceContext](../src/Widgets/Corathing.Widgets.Basics/DataSources/Links/LinkDataSourceContext.cs) 를 쓰고, 연결을 여는 방법만 다르다.
    `send` 로 날 메시지를 보내고 받은 메시지는 `received` 로 나오며, 옵션에 정의한 **장치 포인트**는 명령·응답을 값으로 바꾼다(D-25).
    HTTP 장치(`HttpDevice`: Shelly·Tasmota·Home Assistant 처럼 HTTP 로 조작하는 기기)는 같은 장치 포인트 정의를 쓰되 글자 명령 대신 요청 줄을 보낸다.
    OBS(`Obs`: obs-websocket 5)는 장면·방송·녹화·음소거를 정해진 포인트로 내놓는 전용 데이터소스다(D-28).
    네트워크 프로파일(`NetworkProfiles`)은 IPMate 처럼 어댑터 IPv4 설정을 프로파일로 저장해 두고 골라서 적용한다. 프로파일은 아래의 **항목 목록**으로 나온다(D-31).
    범용 위젯: 값 타일(`ValueTile`), 액션 버튼(`ActionButton`), 토글(`Toggle`: 참거짓 포인트를 보이고 바꿈, 쓸 수 없는 포인트면 표시등), 슬라이더(`Slider`: 숫자 포인트를 `set`), 입력창(`TextInput`: 입력한 글자를 `send`/`set` 으로 보내고 받은 것·보낸 것을 기록으로 보여줌, 간단한 터미널). 시스템 리소스 위젯은 시스템 지표 전용 화면이다.

왜 이렇게 했나:

- **기준 모델은 Grafana 가 아니라 "포인트 + 액션"** (D-20). Grafana 는 보기만 하는 도구라서 조작이 들어갈 자리가 없다.
  Corathing 은 버튼·토글·명령 전송 같은 조작도 하려고 하므로, 홈 자동화(Home Assistant: 상태 + 서비스)나 산업용 HMI·OPC UA(태그 + 메서드)처럼
  값은 읽기 전용으로 두고 바꾸는 일은 이름 있는 액션으로 보낸다. "쓰기 가능한 값" 을 따로 두지 않아 개념이 하나 적고,
  쓰기에 인자·확인·실패 결과가 붙는 경우(PLC 쓰기, 소켓 송신)를 같은 방법으로 다룬다. 그래프·표 같은 보기 쪽은 Grafana 처럼 위젯이 맡는다.
- **계약은 Contracts 에, 데이터소스와 위젯은 플러그인에.** 써드파티가 새 데이터소스를 만들면 기존 범용 위젯이 그대로 붙고, 반대도 된다.
  위젯 옵션은 `[ReferenceCoraDataSourceProperty(typeof(LiveDataSourceContext))]` 처럼 기반 타입을 가리키며, 매니페스트 검증·카탈로그는 하위 타입을 모두 허용한다.
- **MCP 는 위젯과 데이터소스 사이 통로로 쓰지 않는다.** 둘 다 같은 프로세스 안에 있어서 프로세스 간 통신 비용과 타입 손실만 생긴다.
  MCP 가 맞는 자리는 바깥쪽이다: Corathing 을 MCP 서버로 열어 AI 가 레이아웃을 다루게 하거나(백로그), 외부 MCP 서버를 실시간 데이터소스의 한 종류로 붙이는 것.
- 위젯에는 "보이는 동안" 을 알리는 수명주기가 없고, 설정 창의 미리보기 위젯은 Destroy 되지 않는다. 그래서 위젯은 뷰가 화면에 붙어 있는 동안만 구독한다
  ([LiveWidgetContext](../src/Widgets/Corathing.Widgets.Basics/Widgets/Lives/LiveWidgetContext.cs), D-19). 호스트가 표시/숨김을 알려 주게 되면 Contracts 로 옮긴다(백로그).
- 시스템 지표는 Win32 API(`GetSystemTimes`, `GlobalMemoryStatusEx`)와 .NET 기본 API(`DriveInfo`, `NetworkInterface`)만 쓴다(D-18).
  Windows 에 의존하지 않는 계산(CPU 사용률, 속도, 값 추출, 표시 형식)은 따로 두어 리눅스 테스트에서 검증한다.
- **쓰기는 표준 액션 이름으로 맞춘다** (D-22). 토글 위젯은 데이터소스가 무엇인지 모른 채 `toggle` 이 있으면 그것을, 없으면 `set`(현재 값의 반대)을 부른다.
  그래서 사용자 변수든 나중의 시리얼·PLC 데이터소스든 이 두 액션만 맞추면 같은 위젯이 붙는다. 스위치는 누른 순간 모양만 바뀌고, 값은 데이터소스가 새 값을 내야 바뀐다(실패하면 되돌아감).
  사용자 변수는 바깥 장치 없이 "조작 + 보기" 를 해 보는 가장 작은 예이기도 하다. 바뀐 값은 옵션에 그대로 저장되어 재시작해도 남는다.
- 슬라이더는 끄는 동안 값을 계속 보내지 않고, 움직임이 멈춘 뒤 한 번 보낸다. 장치 쪽 쓰기는 느리거나 비쌀 수 있어서다. 보낸 값이 거절되면 손잡이가 실제 값으로 돌아간다.
- **바깥 연결은 필요한 동안만, 연결 상태도 포인트로** (D-23). 소켓은 그 데이터소스를 구독하는 위젯이 있는 동안만 연결해 두고, 구독자 없이 `send` 가 오면 그 메시지만 보내고 끊는다.
  연결 상태(`connected`)는 쓸 수 있는 참거짓 포인트라서, 따로 "연결" 버튼을 만들지 않아도 토글 위젯 하나로 연결·끊기와 상태 표시가 된다.
  보내기(`send`)는 표준 액션이 아니라 소켓·시리얼 고유 액션이다. 날 메시지를 보내는 일은 `set` 의 "포인트에 값" 모양과 맞지 않아서다.
- **장치 명령은 정의로 포인트가 된다** (D-25). 많은 장치(프로젝터, 전원 스위치, 아두이노)는 `PWR 1` 을 받고 `PWR?` 에 `PWR=1` 로 답하는 글자 명령을 쓴다.
  포인트마다 "set 할 때 보낼 글자 틀"(`PWR {value}`), "물어볼 글자"(`PWR?`), "응답에서 값을 찾는 정규식"(`^PWR=(\d)$`)을 옵션에 적으면,
  그 포인트가 일반 포인트처럼 보여서 토글·슬라이더·값 타일이 장치를 모른 채 붙는다. 장치마다 플러그인을 짜거나 스크립트를 넣는 것보다 작고,
  매니페스트(AI)가 장치 설명서를 보고 그대로 쓸 수 있다. 장치가 답하지 않는 포인트(`read` 없음)는 보낸 값을 그대로 믿고,
  답하는 포인트는 set 뒤에 바로 다시 물어 확인한다. 값을 모르는 참거짓 포인트의 toggle 은 짐작하지 않고 거절한다.
  바이너리(Hex) 형식에는 장치 포인트를 쓰지 않는다 — 글자 틀과 정규식이 맞지 않는다.
- **HTTP 기기도 장치 포인트로, OBS 는 전용으로** (D-28). HTTP 로 조작하는 집 안 기기는 소켓 장치와 생김새가 같다: 값을 바꾸는 요청, 값을 묻는 요청, 응답에서 값 찾기.
  그래서 [HTTP 장치](../src/Widgets/Corathing.Widgets.Basics/DataSources/HttpDevices/HttpDeviceDataSourceContext.cs) 는 D-25 의 정의를 그대로 쓰고,
  set·query 자리에 요청 줄(`[메서드] 경로 [본문]`, 예: `/cm?cmnd=Power%20{value}`, `POST /api/services/light/turn_{value} {...}`)을, read 에 응답 본문에서 값을 찾는 정규식을 쓴다.
  `{value}` 는 경로에서는 URL 인코딩, JSON 본문에서는 JSON 이스케이프로 들어간다. 연결이라는 개념이 없어 `connected` 대신 `online`(마지막 요청에 답했나)을 낸다.
  OBS 는 인증(챌린지), 요청 id 짝짓기, 이벤트 구독이 있는 WebSocket 프로토콜이라 글자 틀로는 표현되지 않는다.
  그래서 [OBS 데이터소스](../src/Widgets/Corathing.Widgets.Basics/DataSources/Obs/ObsDataSourceContext.cs) 를 따로 두고, 방송에서 늘 쓰는 것만 포인트로 냈다:
  `scene`(쓰면 장면 전환), `streaming`·`recording`(쓰면 시작/정지), 오디오 입력별 음소거. 나머지는 `request` 액션으로 아무 요청이나 보낸다.
  결과는 둘 다 일반 포인트라 토글·값 타일·액션 버튼이 그대로 붙는다. 비밀번호·토큰은 상태 파일에 암호화해서 저장하고 내보내기에서 뺀다(5장, D-29).
- **항목 목록은 선택 계약으로, 고치는 일도 액션으로** (D-31). 포인트는 값 하나라서 "프로파일 여러 개" 같은 설정 묶음 목록을 범용 위젯이 다룰 수 없었다.
  그래서 목록이 있는 데이터소스만 [ILiveItemSource](../src/Shared/Corathing.Contracts/Live/LiveItems.cs) 를 더 구현한다: 컬렉션(필드 스키마, 항목 액션, 편집 가능 여부)과 항목(id, 제목, 필드 값, 지금 적용됨).
  적용·추가·수정·삭제·복사는 표준 액션(`apply`/`add`/`update`/`remove`/`duplicate`, 인자 `item`·`collection`·필드 id)이라 D-22 의 "쓰기는 액션으로만" 이 그대로 지켜진다.
  인자가 지금의 `이름 → 글자` 사전에 들어가므로 액션 버튼은 고치지 않고 `apply` + `item=office` 로 "이 프로파일 적용" 버튼이 된다. 리스트 위젯(`ItemList`)은 계약만 보고 목록·편집 칸을 그린다.
  플러그인은 워크플로를 모르므로, 리스트의 항목이나 데이터소스 화면에서 위젯을 바로 만들 때는 `CreateWidgetRequestMessage` 를 보내고 대시보드가 받아 만든다.
  네트워크 프로파일 적용은 netsh 명령을 한 번의 관리자 권한 실행(UAC)으로 돌린다. 명령에 들어가는 어댑터 이름·주소는 먼저 검사해서(IPv4 형식, 따옴표·cmd 특수 문자 거부) 매니페스트로 들어온 값이 다른 명령이 되지 않게 한다.
- 지표 데이터소스의 명령 실행은 허용한다(D-21). 사용자가 직접 정한 명령만 돈다는 전제인데, 매니페스트로 들어오면 그 전제가 깨질 수 있어 가져올 때 경고가 백로그에 있다.

## 5. 상태와 저장

### 어떻게 동작하나

- 전체 상태는 `AppDashboardState`([Contracts/Configurations/AppDashboardState.cs](../src/Shared/Corathing.Contracts/Configurations/AppDashboardState.cs)) 하나다.
  프로젝트·워크플로우·위젯·데이터소스가 **평평한 목록**으로 있고 서로 Guid 로 가리킨다. 빠른 조회용 사전은 `RefreshCache()` 가 다시 만든다.
- 파일은 `AppData/Current/cora-organizer-settings.json` 이다. 어느 폴더인지는 `appsettings.json` 의 `Corathing:Organizer` 설정이 정한다.
  기본값은 실행 폴더(`UseAppPathConfiguration: true`)이고, `UseGlobalConfiguration` 이면 `%APPDATA%\Corathing`, 아니면 사용자 지정 경로다.
  기준: [StorageService.cs](../src/Apps/Corathing.Organizer.WPF/Services/StorageService.cs) `GetAppDataPath`.
- 변경이 생길 때마다 바로 저장한다. 저장 중에 들어온 변경은 표시만 해 두었다가 저장이 끝나면 한 번 더 저장해서 잃지 않는다.
  기준: [AppStateService.cs](../src/Apps/Corathing.Organizer.WPF/Services/AppStateService.cs) `PendingWriteAppState`.
- 위젯 옵션(`CustomSettings`)은 파일에서 읽으면 타입 없는 JSON 이다. 위젯을 만들 때 생성기가 위젯의 옵션 타입으로 바꾼다. 데이터소스 옵션도 같다.
- 저장된 데이터소스는 `DataSourceService` 가 **처음 조회될 때** 한꺼번에 컨텍스트로 되살린다(D-14).
- 상태 파일에 로드되지 않은 위젯 타입(플러그인을 뺐거나 이름이 바뀜)이 있으면 그 위젯만 건너뛴다. 상태는 파일에 남아서 플러그인이 돌아오면 다시 보인다(D-15).
- 워크플로우/프로젝트를 복제하면 위젯까지 새 Id 로 깊은 복사한다. 데이터소스는 복사하지 않고 원본과 공유한다(D-5).
- **비밀 값**(토큰·비밀번호)은 옵션 속성에 `[CoraSecret]` 을 붙여 표시한다(지금은 OBS 비밀번호, HTTP 장치 헤더 전체). 상태 파일에 쓸 때 `ISecretService` 가 감싸서
  `corasecret:dpapi:v1:…` 로 저장하고(Windows DPAPI, 현재 사용자), 생성기가 컨텍스트를 만들 때 푼다. 메모리의 옵션은 평문이다.
  예전 파일의 평문은 그대로 읽히고 다음 저장에서 감싸진다. 풀 수 없는 값(다른 PC·다른 Windows 계정)은 비워서 다시 입력하게 한다.
  레이아웃 내보내기는 비밀 값을 빼고, 같은 데이터소스 Id 로 다시 가져오면 매니페스트에 없는 비밀 값은 기존 것을 쓴다. 카탈로그는 `writeOnly` 로 표시한다(D-29).
  기준: [SecretOptions.cs](../src/Shared/Corathing.Contracts.Utils/Secrets/SecretOptions.cs).

### 왜 이렇게 했나

- 데이터소스 복원은 한동안 없었다. 데이터소스는 저장만 되고 되살아나지 않아서, 재시작하면 위젯이 가리키는 Id 를 못 찾고 빈 데이터소스를 새로 만들었다(할 일 목록이 비고 빈 데이터소스가 쌓임).
  시작 순서상 패키지가 읽힌 뒤여야 타입을 알 수 있으므로, 별도 시작 단계를 두지 않고 처음 조회될 때 복원한다.
- 내부 파일은 앱이 쓰는 캐시로 보고 구조를 바꾸지 않았다. 사람과 AI 가 쓰는 형식은 그 위에 따로 둔다(D-8, 7장).

## 6. 화면: 테마와 언어

- 테마는 Light, Dark, **Neon(기본값)** 이다(D-4). [ThemeService](../src/Apps/Corathing.Organizer.WPF/Services/ThemeService.cs) 가 라이브러리별 ResourceDictionary 를 바꿔 끼운다.
  - Neon 은 [Neon.xaml](../src/Shared/Corathing.UI.WPF/Themes/Neon.xaml) 과, MaterialDesign/MahApps/WPF-UI 의 색 키를 덮어쓰는 [NeonOverlay.xaml](../src/Shared/Corathing.UI.WPF/Themes/NeonOverlay.xaml)(가장 마지막에 병합)로 된다.
  - Neon 에서는 창 배경 효과(Mica/Acrylic)를 끈다. 단색 배경 위에서 발광 효과가 살기 때문이다. 강조색은 cyan.
  - 서드파티 컨트롤이 어두운 바탕이 필요한 곳(WebView2 위젯 등)에서 Neon 은 Dark 로 취급한다.
- 언어는 `en_US`, `ko_KR`. 각 어셈블리가 자기 `.resx` 를 `LocalizationService` 에 등록하고, XAML 에서는 `{localization:Localization Key}` 로 쓴다.
  `.resx` 접근 클래스는 손으로 쓴 얇은 래퍼다(D-2).

## 7. AI 가 구성하는 대시보드: 레이아웃 매니페스트

"개발용 대시보드 만들어줘. 왼쪽에 할 일, 가운데 GitHub 알림" 같은 요청을 AI 가 받아 사람 손 없이 대시보드로 만들고,
이미 있는 대시보드를 읽고 고치게 하는 것이 목표다.

### 왜 내부 파일을 직접 쓰게 하지 않나

내부 파일은 AI 에게 어렵다. Guid 로 서로 가리키는 평평한 목록이라 하나만 어긋나도 로드할 때 깨지고, 위젯 타입이 긴 .NET 클래스 이름이며,
옵션에 무엇을 넣을지 알 방법이 없고(enum 은 숫자), 위치를 겹치지 않게 직접 계산해야 하고, 틀려도 무엇이 틀렸는지 알려주지 않는다.
그래서 내부 파일은 그대로 두고 그 위에 **작성용 문서(매니페스트)** 와 **변환·검증 관문**을 두었다(D-8).

### 무엇이 있나

| 산출물 | 무엇 | 코드 |
|---|---|---|
| 레이아웃 매니페스트 (`corathing.layout/v1`) | 프로젝트 → 워크플로우 → 위젯 중첩, 데이터소스 선언. YAML 또는 JSON | [LayoutManifest.cs](../src/Shared/Corathing.Contracts.Utils/Manifests/LayoutManifest.cs) |
| 변환기 | 매니페스트 ⇄ 내부 상태 양방향, 검증, 자동 배치, `@key` 해석 | [LayoutManifestConverter.cs](../src/Shared/Corathing.Contracts.Utils/Manifests/LayoutManifestConverter.cs) |
| 카탈로그 (`corathing.catalog/v1`) | 지금 로드된 위젯·데이터소스의 타입 키, 크기, 옵션 JSON Schema, 기본 옵션, 데이터소스 참조 | [WidgetCatalog.cs](../src/Shared/Corathing.Contracts.Utils/Manifests/WidgetCatalog.cs) |
| 레이아웃 스키마 | 매니페스트 전체 JSON Schema. 위젯 `type` 에 따라 `options` 스키마가 바뀜. 에디터 자동완성용 | [LayoutSchema.cs](../src/Shared/Corathing.Contracts.Utils/Manifests/LayoutSchema.cs) |
| 배치 미리보기 | 검증 결과를 글자 격자로 그림 | [LayoutPreview.cs](../src/Shared/Corathing.Contracts.Utils/Manifests/LayoutPreview.cs) |
| 명령줄 | 위 기능을 앱 실행 파일로 노출. 인자·종료 코드의 기준 | [LayoutCommandLine.cs](../src/Apps/Corathing.Organizer.WPF/Services/LayoutCommandLine.cs) |
| 스킬 | Claude 가 따르는 작업 절차 | [.claude/skills/corathing-layout/SKILL.md](../.claude/skills/corathing-layout/SKILL.md) |
| 예제 | 테스트가 실제로 읽는 예제 | [examples/developer-dashboard.yaml](examples/developer-dashboard.yaml) |

AI 의 작업 흐름은 이렇다: 카탈로그 읽기 → (고칠 때는 현재 레이아웃 내보내기) → YAML 작성 → `--validate-layout` → 진단 줄을 보고 고치고 미리보기 확인 → 사용자 확인 → 앱을 닫고 `--import-layout`.

### 설계에서 정한 것

- **YAML 은 작성용 기본 포맷, 데이터 모델은 JSON 하나** (D-9).
  YAML 은 JSON 데이터 모델의 다른 표기로만 다룬다. 따옴표 없는 값만 bool/숫자/null 로 해석하고 따옴표가 있으면 항상 문자열이라(`name: "123"`), 두 포맷의 의미가 같고 JSON Schema 가 둘 다에 적용된다.
  표준 출력(`-`)은 YAML 이고, 내보낸 YAML 에는 사용법 주석과(스키마 파일이 옆에 있으면) `yaml-language-server` 줄이 붙는다.
- **내부 저장 파일은 YAML 로 바꾸지 않는다** (D-8). 어렵게 만드는 건 문법이 아니라 구조라서 YAML 로 바꿔도 그대로이고,
  앱이 위젯을 옮길 때마다 파일을 다시 써서 주석은 바로 사라지며, 검증 관문 없이 AI 가 직접 고치면 시작할 때 깨진다.
  YAML 의 이득(짧음, 주석, 쓰기 쉬움, 토큰 절약, 자동완성)은 모두 작성할 때 생기므로 거기에만 쓴다.
- **타입은 짧은 키** (D-10). 클래스 이름에서 접미사를 뗀다(`OpenerWidgetContext` → `Opener`, `ToDoDataSourceContext` → `ToDo`). 대소문자 무관, 전체 이름도 받는다.
  패키지끼리 겹치면 전체 이름을 써야 한다. 클래스 이름을 바꾸면 키도 바뀌는 약점이 있어서 명시적 키가 백로그에 있다.
- **데이터소스는 맨 위에 key 로 선언하고 `"@key"` 로 가리킨다** (D-11). Guid 를 AI 가 만들 필요가 없다. 참조 옵션의 타입이 맞는지도 검사한다.
  내보낼 때는 위젯이 가리키는 데이터소스만 내보내고 Guid 를 `@key` 로 바꾼다.
  가져올 때는 선언된 데이터소스만 같은 Id 끼리 교체/추가하고, **선언되지 않은 기존 데이터소스는 지우지 않는다**. 레이아웃 파일 하나로 사용자 데이터를 잃지 않게 하려는 것이다.
- **틀린 곳은 예외가 아니라 경로가 붙은 진단으로** (D-12). 예: `error: projects[0].workflows[0].widgets[2].width: must be between 1 and 8 …`.
  모든 문제를 한 번에 모아 돌려주고, 오류가 하나라도 있으면 아무것도 쓰지 않는다. 모르는 키는 오류다(오타를 조용히 넘기지 않으려고). 위젯 타입 오타에는 비슷한 이름을 제안한다.
  한 자리에서는 원인 하나만 알린다(잘못된 `@key` 뒤에 "Guid 로 바꿀 수 없음" 이 따라 나오지 않게). 기반 타입을 가리키는 참조는 허용되는 타입을 모두 나열한다.
- **위치는 생략할 수 있다.** 위치를 준 위젯을 먼저 놓고(겹침 검사), 나머지는 순서대로 위→아래, 왼→오른쪽 첫 빈자리에 둔다.
  자동 배치 결과를 AI 가 화면 없이 확인할 수 있도록 검증이 통과하면 미리보기 격자를 출력한다.
- **명령줄 가져오기는 앱이 꺼진 상태에서만** (D-13). 앱이 종료할 때 메모리 상태로 파일을 덮어쓰기 때문이다. 가져오기 전에 상태 파일을 `.bak` 으로 백업한다.
  앱 안의 템플릿 갤러리는 실행 중에 적용한다(아래 "템플릿과 갤러리"). 바깥 명령으로 실행 중인 앱에 적용하는 것은 백로그에 있다.
- 변환기·카탈로그·스키마는 UI 와 무관한 `Contracts.Utils` 에 두어 리눅스 CI 에서 단위 테스트한다.

### 템플릿과 갤러리

템플릿은 새 형식이 아니라 **`template:` 블록이 붙은 매니페스트**다(D-27). 블록에는 갤러리에 보일 이름·설명·묶음과 언어별 번역이 있다.
규칙의 기준은 [LayoutTemplate.cs](../src/Shared/Corathing.Contracts.Utils/Manifests/LayoutTemplate.cs), 기본 템플릿은 [Templates/](../src/Apps/Corathing.Organizer.WPF/Templates/) 에 있다.

- **자리표시자**: 글자 안의 `${folder:documents}`, `${app:vscode}`, `${serial:first}` 를 적용할 때 이 PC 값으로 바꾼다.
  찾을 앱과 설치 위치는 `KnownApps` 표에 있다. 템플릿이 아닌 매니페스트의 `${` 는 명령줄 인자일 수 있어서 건드리지 않는다.
- **없으면 뺀다**: 값을 못 찾은 글자는 통째로 빠진다(목록이면 그 항목, 속성이면 그 속성 → 위젯 기본값). 위젯에 `requires: [app:vscode]` 를 달면 없을 때 위젯째 빠진다.
  빠진 것은 경고 진단으로 남아 갤러리와 `--validate-layout` 에 보인다. "깔리지 않은 앱의 바로가기" 처럼 눌러도 안 되는 위젯을 만들지 않으려는 것이다.
- **번역은 원문 통째 일치 표**: `translations.ko.text` 에 `Today: 오늘` 처럼 적으면 이름·제목·옵션 글자 중 원문과 똑같은 것만 바뀐다.
  타입·키·id·포인트·액션 이름과 `@key` 는 식별자라 바꾸지 않는다. 액션 인자(`arguments`)와 장치 명령(`set`/`query`/`read`), OBS 입력 이름(`input`)도
  장치·프로그램에 그대로 가는 값이라 그 아래 전부 바꾸지 않는다 — 버튼 글자는 "곧 시작" 으로 바뀌어도 전환할 OBS 장면 이름은 그대로여야 한다.
  템플릿 하나에 언어를 모두 담아 파일이 언어마다 갈라지지 않게 했다.
- **폴더 두 곳**: 앱 옆 `Templates`(기본)와 앱 데이터 폴더의 `Templates`(사용자·AI). 같은 id 면 사용자 쪽이 이긴다. 갤러리에 "내 템플릿 폴더 열기" 버튼이 있다.
- **갤러리**([TemplateGalleryView](../src/Apps/Corathing.Organizer.WPF/Views/TemplateGalleryView.xaml)): 템플릿을 고르면 이 PC 로 채운 배치 미리보기(글자 격자)와 빠진 것을 보여준다.
  "새 프로젝트로 추가"(merge) 또는 "모든 보드를 이것으로 바꾸기"(replace, 상태 파일을 먼저 백업)를 고른다.
  갤러리는 실행 중인 화면에 바로 적용한다 — 화면이 상태를 직접 바꾸므로 종료 때 덮어쓰기 문제(D-13)가 없다.
- **처음 실행**: 기본 상태 파일과 새로 만든 상태에만 `ShowTemplateGallery: true` 가 있어서, 첫 실행에만 갤러리가 뜬다. 예전 상태 파일에는 없으니 기존 사용자에게는 뜨지 않는다.
- 명령줄 `--validate-layout`/`--import-layout` 에 템플릿 파일을 그대로 넣어도 같은 규칙으로 채운다.
- 검사: 단위 테스트가 기본 템플릿의 형식(번역표 원문이 실제로 쓰이는지, 아는 자리표시자인지, 겹치는 위젯이 없는지)을 보고,
  CI 는 게시본 실행 파일의 `--validate-layout` 으로 진짜 위젯 타입·옵션에 맞는지 본다.

## 8. 빌드, 테스트, 배포

- 빌드: `dotnet build Corathing.sln`. 리눅스에서는 `-p:EnableWindowsTargeting=true` 가 필요하다.
- 테스트: [tests/Corathing.Contracts.Utils.Tests](../tests/Corathing.Contracts.Utils.Tests/) (xUnit v3). .NET 10 SDK 는 예전 VSTest 실행 방식을 지원하지 않아
  [global.json](../global.json) 에서 Microsoft.Testing.Platform 을 지정했다(D-7). `dotnet test --project tests/…` 로 실행한다.
- CI([ci.yml](../.github/workflows/ci.yml)): restore → Debug 빌드 → 테스트 → Release 게시 → 게시 결과에 실행 파일·위젯 DLL·appsettings 가 있는지 검사
  → 게시본으로 기본 템플릿 검증(`--validate-layout`). 위젯 DLL 이 빠지는 문제를 다시 놓치지 않으려고 게시 결과 검사를 넣었다.
  템플릿 검증은 단위 테스트가 위젯 DLL 없이 돌아서 진짜 위젯 타입·옵션과 맞는지는 게시본으로만 볼 수 있기 때문이다.
  이 단계는 게시본이 창 없이 시작해서 위젯 DLL 을 읽는지도 함께 확인한다(실제로 추상 기반 클래스 때문에 시작이 깨진 것을 이 단계가 처음 잡았다).
  명령줄 모드에서는 시작 중 예외를 메시지 상자 대신 표준 오류로 내고 끝나야 CI 가 멈추지 않는다.
- **플랫폼별 구현이 있는 패키지는 앱이 같이 참조한다** (D-24). 위젯 플러그인은 앱이 출력 폴더를 복사해서 `Assembly.LoadFrom` 으로 불러오는데,
  `System.IO.Ports` 처럼 기본 DLL 이 "지원 안 함" 껍데기이고 실제 구현이 `runtimes/win/` 에 있는 패키지는 이 방식으로 고를 수 없다.
  앱이 그 패키지를 참조하면 앱의 deps.json 과 RID 별 게시가 Windows 구현을 고른다. 앱이 플러그인 의존성을 하나 알게 되는 대가가 있지만,
  플러그인마다 로드 컨텍스트(`AssemblyLoadContext` + deps.json)를 따로 두는 것보다 훨씬 작다. CI 는 게시 결과의 `System.IO.Ports.dll` 이 Windows 구현인지 검사한다.
- CD([cd.yml](../.github/workflows/cd.yml)): `v*` 태그(또는 수동 실행) → self-contained 게시 → zip → GitHub Release(D-3).
- 버전: [Directory.Build.props](../Directory.Build.props) 의 `VersionPrefix`(지금 `0.1.0`)가 로컬·CI 빌드 번호다. CD 는 태그에서 `v` 를 뗀 값을 `-p:Version` 으로 넘긴다(D-30).
  앱 설정 화면은 `AssemblyInformationalVersion` 에서 `+커밋` 을 뗀 값을 보여 준다.

## 9. 문서를 어떻게 유지하나

(D-17)

| 문서 | 역할 | 언제 고치나 |
|---|---|---|
| 코드와 테스트 | **명세**. 동작·값의 기준 | — |
| 이 백서 | 지금 코드가 왜 이렇게 생겼는지, 결정 중심 | 구조나 결정을 바꾸는 커밋에서 같이 |
| [backlog.md](backlog.md) | 할 일, 아이디어, 발견한 문제. **추가만 하고 지우지 않음** | 할 일이 생기거나 끝날 때마다 |
| [CLAUDE.md](../CLAUDE.md) | AI 에이전트 작업 지침(빌드 명령, 함정, 문서 규칙) | 작업 방식이 바뀔 때 |
| [README.md](../README.md) | 처음 보는 사람용 소개 | 큰 변화가 있을 때 |
| [history/](history/) | 작업 회고. 당시 기록이라 고치지 않음 | — |

## 10. 지금 없는 것

위젯 간 메시지(`OnMessage`), NavigationService, 서버/인증 실구현, 바깥 명령으로 실행 중인 앱에 레이아웃 적용, 앱 안 AI 구성, WebQuery 위젯 등은 아직 없다. 목록과 순서는 [백로그](backlog.md)를 본다.

---

## 11. 결정 기록

새 결정은 맨 아래에 번호를 이어 붙인다. 바뀐 결정은 지우지 않고 상태를 "대체됨(D-n)" 으로 바꾸고 새 번호를 단다.

| 번호 | 날짜 | 결정 | 이유 | 버린 대안 | 상태 |
|---|---|---|---|---|---|
| D-1 | 2026-04 | 실행 파일은 위젯을 DLL Reference 로 참조하고 실행할 때 리플렉션으로 읽는다 | 위젯은 플러그인. 컴파일 의존이 없어야 써드파티와 같은 경로로 로드 | ProjectReference | 유지 |
| D-2 | 2026-04 | `.resx` 접근 클래스는 손으로 쓴 얇은 래퍼 | 실제로 `ResourceManager` 만 쓰고, 자동 생성 파일의 diff 를 숨기던 관습을 없애려고 | `*.Designer.cs` 자동 생성 | 유지 |
| D-3 | 2026-04 | 배포는 self-contained zip 하나를 GitHub Release 로 | 지금 규모에 충분. 스토어 배포는 필요해지면 별도 워크플로우 | MSIX/WAP 5채널 매트릭스 | 유지 |
| D-4 | 2026-12-15 | Neon 테마를 기본값으로. 서드파티 키는 오버레이로 덮고 창 배경 효과는 끔 | 원하는 기본 스타일. 라이브러리마다 색 키가 달라 마지막에 덮는 방식이 단순 | 라이브러리별 테마 파일 복제 | 유지 |
| D-5 | 2026-12-16 | 복제하면 위젯은 새 Id 로 깊은 복사, 데이터소스는 공유 | 복제한 워크플로우가 같은 할 일 목록 등을 이어서 보는 게 자연스러움 | 데이터소스까지 복사 | 유지 |
| D-6 | 2026-12-16 | 위젯 빌드는 참조 해석 전에, 위젯 출력 폴더는 빌드/게시 후 앱 폴더로 복사하는 MSBuild 타깃 | 예전 타깃은 컴파일 뒤에 돌아 단독 게시가 실패했고, `Private=false` 로 DLL 이 복사되지 않아 실행 시 위젯 로드 실패 | 솔루션 빌드 순서에 기대기 | 유지 |
| D-7 | 2026-12-16 | 테스트는 xUnit v3 + Microsoft.Testing.Platform, UI 무관 로직부터 | .NET 10 SDK 가 VSTest 모드를 지원하지 않음. net10.0 라이브러리는 리눅스 CI 에서 돎 | VSTest | 유지 |
| D-8 | 2026-12-16 | 내부 저장 파일은 그대로 두고 그 위에 레이아웃 매니페스트(작성용 문서)와 검증 관문을 둔다 | AI 에게 어려운 건 내부 파일의 구조. 마이그레이션 없이 앱/위젯 코드에 영향 없음 | 내부 파일을 YAML 로 전환, 내부 구조 개편 | 유지 |
| D-9 | 2026-12-16 | YAML 은 작성용 기본 포맷, 데이터 모델은 JSON 하나(따옴표 없는 값만 타입 추론) | 쓰기 쉽고 짧고 주석 가능. JSON Schema 를 두 포맷에 같이 적용 | TOML, YAML 전용 모델 | 유지 |
| D-10 | 2026-12-16 | 매니페스트 타입은 클래스 이름에서 접미사를 뗀 짧은 키 | 속성을 바꾸지 않고 바로 쓸 수 있음 | 전체 클래스 이름만 | 임시 — 명시적 키로 대체 예정(백로그) |
| D-11 | 2026-12-16 | 데이터소스는 매니페스트 맨 위에 key 로 선언, 옵션에서 `"@key"`. 가져올 때 선언된 것만 교체/추가하고 나머지는 지우지 않음 | AI 가 Guid 를 만들 필요 없음. 레이아웃 파일로 사용자 데이터를 잃지 않음 | Guid 직접 기입, Replace 시 데이터소스 전체 교체 | 유지 |
| D-12 | 2026-12-16 | 매니페스트 문제는 경로가 붙은 진단으로 모두 모아 돌려주고, 오류가 있으면 아무것도 쓰지 않음 | AI 가 스스로 고칠 수 있게. 반쯤 적용된 상태를 만들지 않음 | 첫 오류에서 예외 | 유지 |
| D-13 | 2026-12-16 | 레이아웃 가져오기는 앱이 꺼진 상태에서만, 가져오기 전 백업 | 앱이 종료할 때 메모리 상태로 덮어씀 | 실행 중 파일 수정 | 임시 — 실행 중 적용 예정(백로그) |
| D-14 | 2026-12-16 | 저장된 데이터소스는 처음 조회될 때 한꺼번에 복원 | 패키지가 읽힌 뒤여야 타입을 앎. 시작 단계를 늘리지 않음 | 시작할 때 별도 복원 단계 | 유지 |
| D-15 | 2026-12-16 | 로드되지 않은 위젯 타입은 건너뛰고 상태는 보존 | 플러그인 하나 때문에 앱 전체가 죽지 않게 | 시작 실패, 상태에서 삭제 | 유지 |
| D-16 | 2026-12-16 | Monaco 코드 에디터 위젯 제거 | 넣으려던 기능을 접음. 13MB 자산 제거 | 유지·확장 | 유지 |
| D-17 | 2026-12-16 | 코드가 명세, 설계 기준도 코드. 백로그는 추가만, 백서는 코드에 맞춰 결정 중심으로 | 문서가 코드와 어긋나는 걸 막고, 지난 결정과 할 일의 이력을 남김 | todo/roadmap/milestones/주요요소/설계 문서 분산 | 유지 |
| D-18 | 2026-12-16 | 시스템 지표는 추가 패키지·관리자 권한 없이 Win32/.NET 기본 API 로. 온도·GPU 는 다루지 않음 | 플러그인 의존을 늘리지 않고 누구나 바로 쓰게 | PerformanceCounter 패키지, LibreHardwareMonitor | 유지 |
| D-19 | 2026-12-16 | 실시간 값은 데이터소스가 재서 구독자에게 나눠 줌(참조 카운트로 시작/정지). 위젯은 뷰가 화면에 붙어 있는 동안만 구독 | 위젯이 여럿이어도 측정은 한 번. 미리보기 위젯이 측정을 붙잡지 않게 | 위젯마다 타이머, `OnCreate`/`OnDestroy` 에서 구독 | 대체됨(D-20) — 구독 방식은 그대로 D-20 계약에 들어감 |
| D-20 | 2026-12-16 | 실시간 데이터소스 공통 계약을 Contracts 에: 포인트(읽기 전용 값, 구독, 이력) + 액션(쓰기·명령). 기준 모델은 Grafana 가 아니라 Home Assistant/OPC UA 식 상태 + 액션 | 계측뿐 아니라 조작까지. 어떤 데이터소스든 어떤 범용 위젯에든 붙음. 쓰기를 액션 하나로 다뤄 개념이 적음 | Grafana 식 읽기 전용 쿼리/패널, 쓰기 가능한 포인트, 위젯 간 메시지, MCP 를 내부 통로로 | 유지 |
| D-21 | 2026-12-16 | 지표 데이터소스는 URL 호출과 명령 실행 둘 다 | 로컬 스크립트·CLI 가 가장 흔한 지표 원천 | URL 만 | 유지 — 매니페스트로 들어온 명령 경고 필요(백로그) |
| D-22 | 2026-12-16 | 쓰기 액션 이름을 표준화(`set`: point+value, `toggle`: point). 포인트의 `Writable` 은 힌트일 뿐 쓰기는 액션으로만 | 범용 쓰기 위젯(토글 등)이 데이터소스 종류를 몰라도 붙음. D-20 의 "쓰기는 액션" 을 지키면서 위젯이 쓸 수 있는지 알 수 있음 | 데이터소스마다 자유 이름, 포인트에 직접 쓰기(`Write` 메서드) | 유지 |
| D-23 | 2026-12-16 | 바깥 연결(소켓)은 구독자가 있는 동안만 유지하고, 구독자 없는 `send` 는 잠깐 연결. 연결 상태는 쓸 수 있는 포인트(`connected`), 보내기는 고유 액션 `send` | 보이지 않는 대시보드가 장치 연결을 붙잡지 않음. 연결 제어에 새 위젯이 필요 없음(토글 재사용) | 앱 실행 내내 연결, 연결/끊기 전용 액션과 버튼, 보내기를 `set` 으로 | 유지 |
| D-24 | 2026-12-16 | 플랫폼별 런타임 구현이 있는 패키지(`System.IO.Ports`)는 위젯 플러그인과 앱이 함께 참조하고, 구현은 앱이 제공 | 플러그인 폴더 복사 + `LoadFrom` 으로는 `runtimes/win` 구현을 고를 수 없어 껍데기가 불려 옴 | 플러그인별 `AssemblyLoadContext` + deps.json, 빌드 때 `runtimes/win` DLL 을 위젯 폴더 루트로 복사, P/Invoke 로 직접 구현 | 유지 — 플러그인 로드 컨텍스트를 만들게 되면 다시 본다 |
| D-25 | 2026-12-16 | 소켓·시리얼은 공통 기반(바이트 스트림 연결)을 쓰고, 장치 명령은 옵션의 정의(set 글자 틀, query, 응답 정규식)로 포인트가 된다 | 범용 위젯이 장치를 모른 채 붙음. 장치마다 코드가 필요 없고 AI 가 설명서를 보고 쓸 수 있음 | 장치별 플러그인, 스크립트(파이썬·C#) 훅, 날 메시지만 | 유지 |
| D-26 | 2026-12-17 | 제품 방향은 범용(일상·업무 보드와 장치 제어판 둘 다). 꾸미는 부담은 세 겹으로 낮춘다: 완성된 템플릿 갤러리 → 이 PC 정보로 채우기 → AI 가 매니페스트로 고치기·만들기 | 대부분의 사용자는 직접 꾸미지 않고 기본 구성을 쓴다. 세 겹이 모두 같은 매니페스트 위에 있어 새 형식이 필요 없음 | 한 사용자층에만 집중, 편집 UI 강화 먼저, 앱 안 AI 위젯 먼저(키·비용·개인정보 문제) | 유지 |
| D-27 | 2026-12-17 | 템플릿 = 매니페스트 + `template:` 블록. 자리표시자 `${kind:name}` 는 이 PC 값으로, 못 찾으면 그 항목(또는 `requires` 위젯)을 뺀다. 번역은 원문 통째 일치 표. 기본·사용자 폴더 두 곳, 같은 id 는 사용자 우선. 갤러리는 실행 중 화면에 적용하고 첫 실행에만 자동으로 뜬다 | 템플릿을 AI·사람이 매니페스트와 같은 도구로 쓰고 검증할 수 있음. 없는 앱의 바로가기 같은 죽은 위젯을 만들지 않음. 언어마다 파일이 갈라지지 않음 | 별도 템플릿 형식, 조건식 있는 템플릿 언어, 언어별 템플릿 파일, 미리 만든 상태 JSON, 원격 템플릿 저장소 | 유지 |
| D-28 | 2026-12-17 | HTTP 로 조작하는 기기는 D-25 장치 포인트 정의를 그대로 쓰는 HTTP 장치 데이터소스로(set·query = 요청 줄, read = 응답 정규식). OBS 는 obs-websocket 5 전용 데이터소스로, 장면·방송·녹화·음소거만 포인트로 내고 나머지는 `request` 액션 | 집 안 기기마다 코드가 필요 없고 템플릿·AI 가 기기 설명서를 보고 쓸 수 있음. OBS 는 인증·요청 짝짓기·이벤트가 있어 글자 틀로 표현되지 않음. 둘 다 일반 포인트라 범용 위젯이 붙음 | 기기별 데이터소스(Shelly, Tasmota, Home Assistant 각각), Home Assistant 만 붙이기, 범용 WebSocket 데이터소스 + 글자 틀, OBS 를 지표(HTTP)로 흉내 | 유지 |
| D-29 | 2026-12-17 | 옵션의 비밀 값은 `[CoraSecret]` 으로 표시하고, 상태 파일 안에서 그 값만 DPAPI(현재 사용자)로 감싼다. 레이아웃 내보내기에서는 빼고, 같은 데이터소스를 다시 가져오면 기존 값을 이어 받는다 | 상태 파일과 따로 두면 데이터소스를 지우거나 복제할 때 짝이 어긋난다. 감싼 값이 같은 자리에 있어 기존 저장·복원 흐름이 그대로이고, 예전 평문 파일도 읽힌다. 내보낸 파일은 공유·AI 입력용이라 비밀 값이 있으면 안 된다 | 별도 비밀 파일(Id → 값), Windows 자격 증명 관리자, 상태 파일 전체 암호화(사람·AI 가 못 읽음), 내보낼 때 가리기만(`***`) | 유지 |
| D-30 | 2026-12-17 | 버전은 `Directory.Build.props` 의 `VersionPrefix`(0.1.0)와 릴리스 태그(`v0.1.0` → `-p:Version=0.1.0`)로 정한다. `version.json` 은 지운다 | Nerdbank.GitVersioning 은 CI 복구 때 워크플로에서 빠져 `version.json` 을 읽는 곳이 없었다(앱 버전이 1.0.0.0 으로 나옴). 태그가 곧 릴리스 번호라 따로 맞출 파일이 없다 | Nerdbank.GitVersioning 다시 붙이기(패키지·깊은 clone 필요), `version.json` 만 0.1 로 고치기(여전히 아무도 안 읽음) | 유지 |
| D-31 | 2026-12-21 | 설정 묶음 목록은 선택 계약 `ILiveItemSource`(컬렉션 + 항목)로 낸다. 항목을 적용·고치는 일은 표준 액션 `apply`/`add`/`update`/`remove`/`duplicate` 로 하고 필드는 인자 이름 그대로 넘긴다. 플러그인이 위젯을 만들 때는 `CreateWidgetRequestMessage` 를 보낸다. 첫 구현은 IPMate 를 본뜬 네트워크 프로파일(netsh + UAC) | 포인트 + 액션 모델(D-20, D-22)을 깨지 않고 목록을 다룰 수 있다. 액션 버튼·매니페스트가 바뀌지 않고 그대로 항목 하나를 실행한다. 기존 데이터소스는 바꿀 게 없다 | 버튼을 리스트 위젯으로 바꾸는 모드 전환, 포인트로 목록 흉내(글자 포인트에 JSON), 항목마다 포인트·액션을 동적으로 만들기, 목록 전용 쓰기 경로, 상주 관리자 서비스로 UAC 없이 적용 | 유지 |
