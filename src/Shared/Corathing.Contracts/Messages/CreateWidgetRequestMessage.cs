namespace Corathing.Contracts.Messages;

/// <summary>
/// 대시보드에 위젯을 하나 만들어 달라는 요청. 플러그인은 워크플로를 모르므로 이 메시지를 <c>WeakReferenceMessenger.Default</c> 로 보내고,
/// 대시보드가 받아서 <see cref="SourceWidgetId"/> 가 있는 워크플로(없으면 지금 선택된 워크플로)에 넣는다.
/// 예: 리스트 위젯의 항목에서 "버튼 위젯으로 만들기", 데이터소스 설정에서 "리스트 위젯 만들기".
/// </summary>
/// <param name="WidgetContextTypeName">만들 위젯 컨텍스트의 전체 타입 이름.</param>
/// <param name="CustomSettings">위젯 옵션 객체. 그 위젯의 옵션 타입이어야 한다. null 이면 기본 옵션.</param>
/// <param name="Title">위젯 제목. null 이면 기본 제목.</param>
/// <param name="SourceWidgetId">요청을 보낸 위젯. 같은 워크플로에 넣는다.</param>
public sealed record CreateWidgetRequestMessage(
    string WidgetContextTypeName,
    object? CustomSettings = null,
    string? Title = null,
    Guid? SourceWidgetId = null);
