using Corathing.Widgets.Basics.Widgets.Lives;

namespace Corathing.Widgets.Basics.Widgets.ItemLists;

public partial class ItemListWidget
{
    public ItemListWidget()
    {
        InitializeComponent();
        LiveWidgetViewAttacher.Register(this);
    }
}
