using System.Diagnostics;
using Avalonia.Controls.Metadata;
using Avalonia.VisualTree;
using TabView.Avalonia.Primitives;

namespace TabView.Avalonia;

[DebuggerDisplay($"{nameof(TabsViewItem)}({{Header}})")]
[PseudoClasses(":separator-hidden", ":pressed")]
public class TabsViewItem : TabItem
{
    #region Private Fields

    private int _previousZIndex;
    private IPointer? _middleClickPointer;

    #endregion
    
    #region Avalonia Properties

    public static readonly StyledProperty<double> XProperty =
        AvaloniaProperty.Register<TabsViewItem, double>(nameof(X));

    public static readonly StyledProperty<double> YProperty =
        AvaloniaProperty.Register<TabsViewItem, double>(nameof(Y));

    public static readonly DirectProperty<TabsViewItem, bool> IsDraggingProperty =
        AvaloniaProperty.RegisterDirect<TabsViewItem, bool>(nameof(IsDragging),
            o => o.IsDragging, (o, v) => o.IsDragging = v);
    
    public static readonly DirectProperty<TabsViewItem, int> LogicalIndexProperty =
        AvaloniaProperty.RegisterDirect<TabsViewItem, int>(nameof(LogicalIndex),
            o => o.LogicalIndex, (o, v) => o.LogicalIndex = v);

    public static readonly DirectProperty<TabsViewItem, bool> IsSiblingDraggingProperty =
        AvaloniaProperty.RegisterDirect<TabsViewItem, bool>(nameof(IsSiblingDragging),
            o => o.IsSiblingDragging, (o, v) => o.IsSiblingDragging = v);

    #endregion

    #region Public Properties

    internal LeftPressedThumb? DragThumb { get; private set; }

    public double X
    {
        get => GetValue(XProperty);
        set => SetValue(XProperty, value);
    }

    public double Y
    {
        get => GetValue(YProperty);
        set => SetValue(YProperty, value);
    }

    public int LogicalIndex
    {
        get;
        internal set => SetAndRaise(LogicalIndexProperty, ref field, value);
    }

    public bool IsDragging
    {
        get;
        internal set => SetAndRaise(IsDraggingProperty, ref field, value);
    }

    public bool IsSiblingDragging
    {
        get;
        internal set => SetAndRaise(IsSiblingDraggingProperty, ref field, value);
    }

    #endregion

    #region Routed Events

    public static readonly RoutedEvent<RoutedEventArgs> MiddleClick =
        RoutedEvent.Register<TabsViewItem, RoutedEventArgs>(nameof(MiddleClick), RoutingStrategies.Bubble);

    public static readonly RoutedEvent<DragTabDragStartedEventArgs> DragStarted =
        RoutedEvent.Register<TabsViewItem, DragTabDragStartedEventArgs>(nameof(DragStarted), RoutingStrategies.Bubble);

    public static readonly RoutedEvent<DragTabDragDeltaEventArgs> DragDelta =
        RoutedEvent.Register<TabsViewItem, DragTabDragDeltaEventArgs>(nameof(DragDelta), RoutingStrategies.Bubble);

    public static readonly RoutedEvent<DragTabDragCompletedEventArgs> DragCompleted =
        RoutedEvent.Register<TabsViewItem, DragTabDragCompletedEventArgs>(nameof(DragCompleted), RoutingStrategies.Bubble);

    public static readonly RoutedEvent<DragTabDragDeltaEventArgs> PreviewDragDelta =
        RoutedEvent.Register<TabsViewItem, DragTabDragDeltaEventArgs>(nameof(PreviewDragDelta), RoutingStrategies.Tunnel);
    
    #endregion

    protected override void OnApplyTemplate(TemplateAppliedEventArgs e)
    {
        base.OnApplyTemplate(e);

        if (DragThumb is { } previous)
        {
            previous.DragStarted -= ThumbOnDragStarted;
            previous.DragDelta -= ThumbOnDragDelta;
            previous.DragCompleted -= ThumbOnDragCompleted;
        }

        DragThumb = e.NameScope.Find<LeftPressedThumb>("PART_Thumb");
        if (DragThumb is not { } thumb)
            return;

        thumb.DragStarted += ThumbOnDragStarted;
        thumb.DragDelta += ThumbOnDragDelta;
        thumb.DragCompleted += ThumbOnDragCompleted;
    }

    protected override void OnPointerEntered(PointerEventArgs e)
    {
        base.OnPointerEntered(e);

        if (IsSelected || IsDragging)
            return;
        
        _previousZIndex = ZIndex;
        ZIndex = ZIndexes.PointerOver;
    }
    
    protected override void OnPointerExited(PointerEventArgs e)
    {
        base.OnPointerExited(e);

        if (!(IsSelected || IsDragging))
            ZIndex = _previousZIndex;
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);

        if (change.Property == IsSelectedProperty && change.GetNewValue<bool>())
            ZIndex = ZIndexes.Selected;

        if (change.Property == IsSelectedProperty || change.Property == IsPointerOverProperty ||
            change.Property == IsDraggingProperty)
            (this.GetVisualParent() as TabsPanel)?.UpdateTabSeparators();
    }

    internal void SetSeparatorHidden(bool hidden) => PseudoClasses.Set(":separator-hidden", hidden);

    public override string ToString()
    {
        return $"{nameof(TabsViewItem)}.{nameof(Header)}:{Header}";
    }

    internal void ClearReusableContent()
    {
        Icon = null;
        IconTemplate = null;
        Header = null;
        HeaderTemplate = null;
        Content = null;
        ContentTemplate = null;
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        var properties = e.GetCurrentPoint(this).Properties;
        if (properties.PointerUpdateKind == PointerUpdateKind.MiddleButtonPressed && !properties.IsLeftButtonPressed)
        {
            _middleClickPointer = e.Pointer;
            e.Pointer.Capture(this);
            e.Handled = true;
            return;
        }

        base.OnPointerPressed(e);
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        if (_middleClickPointer == e.Pointer &&
            e.GetCurrentPoint(this).Properties.PointerUpdateKind == PointerUpdateKind.MiddleButtonReleased)
        {
            _middleClickPointer = null;
            e.Pointer.Capture(null);
            e.Handled = true;
            if (IsEffectivelyEnabled && new Rect(Bounds.Size).Contains(e.GetPosition(this)))
                RaiseEvent(new RoutedEventArgs(MiddleClick, this));
            return;
        }

        base.OnPointerReleased(e);
    }

    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
    {
        if (_middleClickPointer == e.Pointer)
            _middleClickPointer = null;
        base.OnPointerCaptureLost(e);
    }

    private void ThumbOnDragStarted(object? sender, VectorEventArgs args)
    {
        PseudoClasses.Set(":pressed", true);
        RaiseEvent(new DragTabDragStartedEventArgs(DragStarted, this, args));
    }
    
    private void ThumbOnDragDelta(object? sender, VectorEventArgs e)
    {
        if (sender is not LeftPressedThumb thumb)
            return;
        var preview = new DragTabDragDeltaEventArgs(PreviewDragDelta, this, e)
        {
            PointerScreenPosition = thumb.LastScreenPosition
        };
        RaiseEvent(preview);
        if (!preview.Handled)
        {
            RaiseEvent(new DragTabDragDeltaEventArgs(DragDelta, this, e)
            {
                PointerScreenPosition = preview.PointerScreenPosition
            });
        }
    }

    private void ThumbOnDragCompleted(object? sender, VectorEventArgs e)
    {
        PseudoClasses.Set(":pressed", false);
        var args = new DragTabDragCompletedEventArgs(DragCompleted, this, e);
        RaiseEvent(args);
    }
}
