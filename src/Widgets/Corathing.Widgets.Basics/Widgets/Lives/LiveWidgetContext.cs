using Corathing.Contracts.Bases;

namespace Corathing.Widgets.Basics.Widgets.Lives;

/// <summary>
/// 실시간 데이터소스를 구독하는 위젯의 기반. 뷰가 화면에 붙어 있는 동안만 구독한다.
/// <para>
/// 위젯에는 "보이는 동안" 을 알리는 수명주기가 없고, 설정 창의 미리보기 위젯은 Destroy 되지 않는다.
/// 그래서 뷰가 <see cref="LiveWidgetViewAttacher"/> 로 Loaded/Unloaded 를 알려 준다.
/// </para>
/// </summary>
public abstract class LiveWidgetContext : WidgetContext
{
    private IDisposable? _subscription;
    private int _attachedViews;

    public bool IsAttached => _attachedViews > 0;

    public void Attach()
    {
        _attachedViews++;
        if (_attachedViews == 1)
            Resubscribe();
    }

    public void Detach()
    {
        if (_attachedViews == 0)
            return;
        _attachedViews--;
        if (_attachedViews == 0)
            DropSubscription();
    }

    /// <summary>
    /// 지금 구독할 대상으로 구독을 만든다. 대상이 없으면 null.
    /// </summary>
    protected abstract IDisposable? CreateSubscription();

    /// <summary>
    /// 구독 대상(데이터소스, 포인트)이 바뀌었을 때 부른다. 화면에 없으면 끊기만 한다.
    /// </summary>
    protected void Resubscribe()
    {
        DropSubscription();
        if (IsAttached)
            _subscription = CreateSubscription();
    }

    public override void OnDestroy()
    {
        _attachedViews = 0;
        DropSubscription();
    }

    private void DropSubscription()
    {
        _subscription?.Dispose();
        _subscription = null;
    }
}
