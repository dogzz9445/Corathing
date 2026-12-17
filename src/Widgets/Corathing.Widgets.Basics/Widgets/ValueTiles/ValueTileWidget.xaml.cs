using Corathing.Widgets.Basics.Widgets.Lives;

namespace Corathing.Widgets.Basics.Widgets.ValueTiles;

public partial class ValueTileWidget
{
    public ValueTileWidget()
    {
        InitializeComponent();
        LiveWidgetViewAttacher.Register(this);
    }
}
