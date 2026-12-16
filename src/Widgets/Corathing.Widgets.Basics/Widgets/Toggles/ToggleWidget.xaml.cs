using Corathing.Widgets.Basics.Widgets.Lives;

namespace Corathing.Widgets.Basics.Widgets.Toggles;

public partial class ToggleWidget
{
    public ToggleWidget()
    {
        InitializeComponent();
        LiveWidgetViewAttacher.Register(this);
    }
}
