using Corathing.Widgets.Basics.Widgets.Lives;

namespace Corathing.Widgets.Basics.Widgets.Sliders;

public partial class SliderWidget
{
    public SliderWidget()
    {
        InitializeComponent();
        LiveWidgetViewAttacher.Register(this);
    }
}
