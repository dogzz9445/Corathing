using System.Collections.Specialized;
using System.Windows;

using Corathing.Widgets.Basics.Widgets.Lives;

namespace Corathing.Widgets.Basics.Widgets.TextInputs;

public partial class TextInputWidget
{
    private TextInputWidgetContext? _context;

    public TextInputWidget()
    {
        InitializeComponent();
        LiveWidgetViewAttacher.Register(this);
        DataContextChanged += OnDataContextChanged;
    }

    private void OnDataContextChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (_context != null)
            _context.LogLines.CollectionChanged -= OnLogChanged;
        _context = e.NewValue as TextInputWidgetContext;
        if (_context != null)
            _context.LogLines.CollectionChanged += OnLogChanged;
    }

    // 새 줄이 오면 맨 아래로. 사용자가 위로 올려 보고 있으면 그대로 둔다.
    private void OnLogChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        var atBottom = LogScroll.VerticalOffset >= LogScroll.ScrollableHeight - 4;
        if (atBottom || e.Action == NotifyCollectionChangedAction.Reset)
            Dispatcher.BeginInvoke(LogScroll.ScrollToEnd);
    }
}
