namespace Corathing.Contracts.Live;

/// <summary>
/// 위젯이 붙어서 쓰는 데이터소스의 공통 계약.
/// <list type="bullet">
/// <item><b>포인트</b>: 이름 붙은 값. 읽기 전용이고 구독하면 바뀔 때마다 알림을 받는다.</item>
/// <item><b>액션</b>: 데이터소스에 시키는 일. 값을 바꾸는 것(쓰기, 명령 전송)은 모두 액션이다.</item>
/// </list>
/// 어떤 위젯이든 이 계약만 알면 어떤 데이터소스에든 붙을 수 있다. 구현은 보통 <see cref="LiveDataHub"/> 에 맡긴다.
/// </summary>
public interface ILiveDataSource
{
    IReadOnlyList<LivePointInfo> Points { get; }

    /// <summary>
    /// 포인트 목록이 바뀌었다 (예: 드라이브가 생김).
    /// </summary>
    event EventHandler? PointsChanged;

    IReadOnlyList<LiveActionInfo> Actions { get; }

    /// <summary>
    /// 포인트마다 남기는 이력 개수.
    /// </summary>
    int HistoryCapacity { get; }

    LiveValue? GetLatest(string pointId);

    /// <summary>
    /// 오래된 값부터. 이력을 남기지 않으면 빈 목록.
    /// </summary>
    IReadOnlyList<LiveValue> GetHistory(string pointId);

    /// <summary>
    /// <paramref name="pointId"/> 가 null 이면 모든 포인트. 이미 값이 있으면 바로 한 번씩 알린다.
    /// 구독자가 하나라도 있는 동안만 데이터소스가 값을 갱신한다. Dispose 하면 구독이 끝난다.
    /// 알림은 첫 구독을 한 스레드(보통 UI 스레드)에서 온다.
    /// </summary>
    IDisposable Subscribe(string? pointId, Action<LivePointUpdate> onUpdate);

    Task<LiveActionResult> InvokeAsync(
        string actionId,
        IReadOnlyDictionary<string, string>? arguments = null,
        CancellationToken cancellationToken = default);
}
