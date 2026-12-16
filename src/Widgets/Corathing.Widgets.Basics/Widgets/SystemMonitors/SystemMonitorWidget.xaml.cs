using System.Windows;

namespace Corathing.Widgets.Basics.Widgets.SystemMonitors;

/// <summary>
/// 화면에 붙어 있는 동안만 컨텍스트가 데이터소스를 구독하도록 Attach/Detach 를 알린다.
/// </summary>
public partial class SystemMonitorWidget
{
    private SystemMonitorWidgetContext? _attached;

    public SystemMonitorWidget()
    {
        InitializeComponent();
        Loaded += (_, _) => AttachTo(DataContext as SystemMonitorWidgetContext);
        Unloaded += (_, _) => AttachTo(null);
        DataContextChanged += OnDataContextChanged;
    }

    private void OnDataContextChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (IsLoaded)
            AttachTo(e.NewValue as SystemMonitorWidgetContext);
    }

    private void AttachTo(SystemMonitorWidgetContext? context)
    {
        if (ReferenceEquals(_attached, context))
            return;
        _attached?.Detach();
        _attached = context;
        _attached?.Attach();
    }
}
