using Corathing.Contracts.Live;

namespace Corathing.Contracts.DataContexts;

/// <summary>
/// 위젯이 붙어서 값을 읽고(포인트) 일을 시키는(액션) 데이터소스의 기반 클래스.
/// <see cref="ILiveDataSource"/> 의 공통 동작은 <see cref="Hub"/> 가 맡는다.
/// <para>
/// 상속하는 쪽은 <see cref="OnStartLive"/>/<see cref="OnStopLive"/> 에서 측정을 켜고 끄고,
/// 값이 나오면 <c>Hub.Publish</c> 를 부르고, 액션이 있으면 <see cref="Actions"/> 와 <see cref="OnInvokeAsync"/> 를 덮어쓴다.
/// <see cref="OnDestroy"/> 를 덮어쓰면 base 를 꼭 부른다.
/// </para>
/// </summary>
public abstract class LiveDataSourceContext : DataSourceContext, ILiveDataSource
{
    protected LiveDataSourceContext()
    {
        Hub = new LiveDataHub(OnStartLive, OnStopLive);
        Hub.PointsChanged += (_, _) => PointsChanged?.Invoke(this, EventArgs.Empty);
    }

    protected LiveDataHub Hub { get; }

    public event EventHandler? PointsChanged;

    public IReadOnlyList<LivePointInfo> Points => Hub.Points;

    public virtual IReadOnlyList<LiveActionInfo> Actions => [];

    public int HistoryCapacity => Hub.HistoryCapacity;

    /// <summary>
    /// 구독자가 있어 값을 갱신하는 중. (ObservableRecipient.IsActive 와는 다르다.)
    /// </summary>
    public bool IsLive => Hub.IsActive;

    public LiveValue? GetLatest(string pointId) => Hub.GetLatest(pointId);

    public IReadOnlyList<LiveValue> GetHistory(string pointId) => Hub.GetHistory(pointId);

    /// <summary>
    /// 그래프용. 숫자가 아닌 값은 <see cref="LiveValue.AsDouble"/> 규칙으로 바꾼다.
    /// </summary>
    public double[] GetNumberHistory(string pointId)
        => Hub.GetHistory(pointId).Select(v => v.IsGood ? v.AsDouble() : double.NaN).ToArray();

    public IDisposable Subscribe(string? pointId, Action<LivePointUpdate> onUpdate) => Hub.Subscribe(pointId, onUpdate);

    public async Task<LiveActionResult> InvokeAsync(
        string actionId,
        IReadOnlyDictionary<string, string>? arguments = null,
        CancellationToken cancellationToken = default)
    {
        var action = Actions.FirstOrDefault(a => a.Id == actionId);
        if (action == null)
        {
            return LiveActionResult.Fail(Actions.Count == 0
                ? $"'{Name}' has no actions."
                : $"unknown action '{actionId}'. Available: {string.Join(", ", Actions.Select(a => a.Id))}");
        }

        arguments ??= new Dictionary<string, string>();
        var missing = (action.Parameters ?? [])
            .Where(p => p.Required && (!arguments.TryGetValue(p.Name, out var value) || string.IsNullOrEmpty(value)))
            .Select(p => p.Name)
            .ToList();
        if (missing.Count > 0)
            return LiveActionResult.Fail($"action '{actionId}' needs: {string.Join(", ", missing)}");

        try
        {
            return await OnInvokeAsync(action, arguments, cancellationToken);
        }
        catch (OperationCanceledException)
        {
            return LiveActionResult.Fail("cancelled");
        }
        catch (Exception exception)
        {
            return LiveActionResult.Fail(exception.Message);
        }
    }

    protected virtual void OnStartLive()
    {
    }

    protected virtual void OnStopLive()
    {
    }

    protected virtual Task<LiveActionResult> OnInvokeAsync(
        LiveActionInfo action,
        IReadOnlyDictionary<string, string> arguments,
        CancellationToken cancellationToken)
        => Task.FromResult(LiveActionResult.Fail($"action '{action.Id}' is not implemented."));

    public override void OnDestroy()
    {
        Hub.Shutdown();
    }
}
