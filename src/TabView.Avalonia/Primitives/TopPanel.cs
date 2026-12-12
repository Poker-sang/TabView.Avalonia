using System.Linq;

namespace TabView.Avalonia.Primitives;

public sealed class TopPanel : Panel
{
    private PartsStruct? _parts;
    private int _lastChildrenCount;

    private PartsStruct? TryGetParts()
    {
        if (_parts.HasValue && _lastChildrenCount == Children.Count)
            return _parts.Value;

        if (Children.Count < 7)
            return null;

        var leftContent = Children.FirstOrDefault(a => a.Name == "PART_LeftHeaderContent");
        var leftThumb = Children.FirstOrDefault(a => a.Name == "PART_LeftDragWindowThumb");
        var tabs = Children.FirstOrDefault(a => a.Name == "PART_ItemsPresenter");
        var addBtn = Children.FirstOrDefault(a => a.Name == "PART_AddItemButton");
        var midThumb = Children.FirstOrDefault(a => a.Name == "PART_MiddleDragWindowThumb");
        var rightThumb = Children.FirstOrDefault(a => a.Name == "PART_RightDragWindowThumb");
        var rightContent = Children.FirstOrDefault(a => a.Name == "PART_RightHeaderContent");

        if (leftContent is null || leftThumb is null || tabs is null || addBtn is null
            || midThumb is null || rightThumb is null || rightContent is null)
            return null;

        _lastChildrenCount = Children.Count;
        _parts = new PartsStruct
        {
            LeftHeaderContent = leftContent,
            LeftDragWindowThumb = leftThumb,
            TabsControl = tabs,
            AddTabButton = addBtn,
            MiddleDragWindowThumb = midThumb,
            RightDragWindowThumb = rightThumb,
            RightHeaderContent = rightContent
        };

        return _parts.Value;
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        // Defer a layout pass so that children are ready when we first try to resolve parts
        Dispatcher.UIThread.Post(InvalidateMeasure, DispatcherPriority.Loaded);
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        if (TryGetParts() is not { } p)
            return default;

        var height = 0d;
        var width = 0d;

        MeasureControl(p.LeftDragWindowThumb);
        MeasureControl(p.RightDragWindowThumb);
        MeasureControl(p.LeftHeaderContent);
        MeasureControl(p.RightHeaderContent);
        MeasureControl(p.AddTabButton);
        MeasureControl(p.TabsControl);
        MeasureControl(p.MiddleDragWindowThumb);

        return new Size(double.IsFinite(availableSize.Width) ? double.Max(availableSize.Width, width) : width, height);

        void MeasureControl(Control control)
        {
            control.Measure(new Size(double.Max(0, availableSize.Width - width), availableSize.Height));
            width += control.DesiredSize.Width;
            height = double.Max(height, control.DesiredSize.Height);
        }
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        if (TryGetParts() is not { } parts)
            return finalSize;

        var height = double.Max(parts.TabsControl.DesiredSize.Height, finalSize.Height);
        var x = 0d;
        Arrange(parts.LeftDragWindowThumb);
        Arrange(parts.LeftHeaderContent);

        // Reserve both ends of the strip, then give any space left by the tabs to the drag area.
        var available = double.Max(0, finalSize.Width - x - parts.AddTabButton.DesiredSize.Width
            - parts.RightHeaderContent.DesiredSize.Width - parts.RightDragWindowThumb.DesiredSize.Width);
        var tabsWidth = double.Min(available, parts.TabsControl.DesiredSize.Width);
        Arrange(parts.TabsControl, tabsWidth);
        Arrange(parts.AddTabButton);
        Arrange(parts.MiddleDragWindowThumb, available - tabsWidth);
        Arrange(parts.RightHeaderContent);
        Arrange(parts.RightDragWindowThumb);
        return finalSize;

        void Arrange(Control control, double? width = null)
        {
            var slotWidth = width ?? control.DesiredSize.Width;
            control.Arrange(new Rect(x, 0, slotWidth, height));
            x += slotWidth;
        }
    }

    private readonly struct PartsStruct
    {
        public Control LeftDragWindowThumb { get; init; }
        public Control LeftHeaderContent { get; init; }
        public Control TabsControl { get; init; }
        public Control AddTabButton { get; init; }
        public Control MiddleDragWindowThumb { get; init; }
        public Control RightHeaderContent { get; init; }
        public Control RightDragWindowThumb { get; init; }
    }
}
