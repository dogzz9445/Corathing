using System.Windows;

namespace Corathing.Widgets.Basics.Widgets.Lives;

/// <summary>
/// 뷰가 화면에 붙고 떨어질 때 DataContext 의 <see cref="LiveWidgetContext"/> 에 Attach/Detach 를 알린다.
/// 뷰 생성자에서 <c>LiveWidgetViewAttacher.Register(this)</c> 한 줄로 쓴다.
/// </summary>
public static class LiveWidgetViewAttacher
{
    public static void Register(FrameworkElement view)
    {
        LiveWidgetContext? attached = null;

        void AttachTo(LiveWidgetContext? context)
        {
            if (ReferenceEquals(attached, context))
                return;
            attached?.Detach();
            attached = context;
            attached?.Attach();
        }

        view.Loaded += (_, _) => AttachTo(view.DataContext as LiveWidgetContext);
        view.Unloaded += (_, _) => AttachTo(null);
        view.DataContextChanged += (_, e) =>
        {
            if (view.IsLoaded)
                AttachTo(e.NewValue as LiveWidgetContext);
        };
    }
}
