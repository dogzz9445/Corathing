using Corathing.Widgets.Basics.Widgets.Lives;

namespace Corathing.Widgets.Basics.Widgets.SystemMonitors;

public partial class SystemMonitorWidget
{
    public SystemMonitorWidget()
    {
        InitializeComponent();
        LiveWidgetViewAttacher.Register(this);
    }
}
