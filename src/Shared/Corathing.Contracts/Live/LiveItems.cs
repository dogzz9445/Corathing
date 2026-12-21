namespace Corathing.Contracts.Live;

/// <summary>
/// 항목 목록(컬렉션)을 내는 실시간 데이터소스의 선택 계약. 예: 네트워크 프로파일 목록.
/// <para>
/// 포인트가 값 하나라면 항목은 "이름 붙은 설정 묶음" 여러 개다. 항목을 바꾸거나 적용하는 일은 포인트처럼 모두 액션으로 한다
/// (<see cref="LiveActions.Apply"/>, <see cref="LiveActions.Add"/>, <see cref="LiveActions.Update"/>, <see cref="LiveActions.Remove"/>, <see cref="LiveActions.Duplicate"/>).
/// 리스트 위젯처럼 이 계약만 아는 위젯은 어떤 항목 데이터소스에든 붙는다.
/// </para>
/// </summary>
public interface ILiveItemSource
{
    IReadOnlyList<LiveCollectionInfo> Collections { get; }

    /// <summary>
    /// 컬렉션의 지금 항목들. 없는 컬렉션이면 빈 목록.
    /// </summary>
    IReadOnlyList<LiveItem> GetItems(string collectionId);

    /// <summary>
    /// 항목이 더해지거나 바뀌거나 적용 상태(<see cref="LiveItem.IsActive"/>)가 바뀌었다. 인자는 컬렉션 id.
    /// </summary>
    event EventHandler<string>? ItemsChanged;
}

/// <summary>
/// 항목 목록 하나의 설명.
/// </summary>
/// <param name="Id">데이터소스 안에서 고유한 id (예: "profiles"). 액션의 <see cref="LiveActions.CollectionArgument"/> 에 쓴다.</param>
/// <param name="Fields">항목이 가진 값들. 편집 화면은 이걸로 입력칸을 만들고, 액션 인자 이름도 필드 id 를 그대로 쓴다.</param>
/// <param name="ItemActions">항목 하나에 하는 액션 id (인자 <see cref="LiveActions.ItemArgument"/>). 첫 번째가 기본 동작이다.</param>
/// <param name="Editable"><see cref="LiveActions.Add"/>/<see cref="LiveActions.Update"/>/<see cref="LiveActions.Remove"/> 로 고칠 수 있다.</param>
public sealed record LiveCollectionInfo(
    string Id,
    string Name,
    IReadOnlyList<LiveItemFieldInfo> Fields,
    IReadOnlyList<string> ItemActions,
    bool Editable = false,
    string? Description = null);

/// <param name="Kind">입력칸 모양. 참거짓은 체크박스, 나머지는 글자 입력. 값은 늘 글자로 주고받는다.</param>
public sealed record LiveItemFieldInfo(
    string Id,
    string Name,
    LiveValueKind Kind = LiveValueKind.Text,
    bool Required = false,
    string? Description = null);

/// <summary>
/// 항목 하나. 값은 필드 id → 글자.
/// </summary>
/// <param name="IsActive">지금 적용된 항목 (예: 어댑터의 지금 설정과 같은 프로파일).</param>
public sealed record LiveItem(
    string Id,
    string Title,
    string? Subtitle,
    IReadOnlyDictionary<string, string> Fields,
    bool IsActive = false);
