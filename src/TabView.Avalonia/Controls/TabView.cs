using System;
using System.Collections;
using System.Collections.Generic;
using System.Windows.Input;
using Avalonia.Controls.Presenters;
using Avalonia.Controls.Shapes;
using Avalonia.VisualTree;
using TabView.Avalonia.Primitives;

namespace TabView.Avalonia;

public class TabsView : TabbedPage
{
    #region Constants

    private const double DefaultTabWidth = 140;

    public const double WindowsAndLinuxDefaultLeftThumbWidth = 4d;
    public const double MacOsDefaultLeftThumbWidth = 80d;

    public const double WindowsDefaultRightThumbWidth = 160d;
    public const double MacOsDefaultRightThumbWidth = 50d;

    #endregion

    #region Private Fields

    private readonly TabsPanel _tabsPanel;
    private TabsViewItem? _draggedItem;
    private DragTabControl? _tabControl;
    private INameScope? _tabControlParts;

    // Inter-tab state: active during a tear-off / floating window drag
    private FloatingDragState? _floatingState;
    private IPointer? _capturedPointer;

    // Pointer position relative to DragTabItem at drag start (DIPs).
    // Captured once so that tear-off preserves the original grab point.
    private Point _dragStartPointerInTab;

    #endregion

    private static readonly HashSet<TabsView> LoadedInstances = [];

    #region Avalonia Properties

    public static readonly StyledProperty<double> AdjacentHeaderItemOffsetProperty =
        AvaloniaProperty.Register<TabsView, double>(nameof(AdjacentHeaderItemOffset), defaultValue: 0);

    public static readonly StyledProperty<double> TabItemWidthProperty =
        AvaloniaProperty.Register<TabsView, double>(nameof(TabItemWidth), defaultValue: DefaultTabWidth);

    public static readonly StyledProperty<bool> ShowDefaultCloseButtonProperty =
        AvaloniaProperty.Register<TabsView, bool>(nameof(ShowDefaultCloseButton), defaultValue: true);

    public static readonly StyledProperty<bool> ShowDefaultAddButtonProperty =
        AvaloniaProperty.Register<TabsView, bool>(nameof(ShowDefaultAddButton), defaultValue: true);

    public static readonly StyledProperty<int> FixedHeaderCountProperty =
        AvaloniaProperty.Register<TabsView, int>(nameof(FixedHeaderCount), defaultValue: 0);

    public static readonly StyledProperty<double> LeftIndentProperty =
        AvaloniaProperty.Register<TabsView, double>(nameof(LeftIndent),
            defaultValue: OperatingSystem.IsMacOS() ? MacOsDefaultLeftThumbWidth : WindowsAndLinuxDefaultLeftThumbWidth);

    public static readonly StyledProperty<double> RightIndentProperty =
        AvaloniaProperty.Register<TabsView, double>(nameof(RightIndent),
            defaultValue: OperatingSystem.IsWindows() ? WindowsDefaultRightThumbWidth : MacOsDefaultRightThumbWidth);

    public static readonly StyledProperty<object?> LeftContentProperty =
        AvaloniaProperty.Register<TabsView, object?>(nameof(LeftContent));

    public static readonly StyledProperty<object?> LeftHeaderContentProperty =
        AvaloniaProperty.Register<TabsView, object?>(nameof(LeftHeaderContent));
    
    public static readonly StyledProperty<object?> RightHeaderContentProperty =
        AvaloniaProperty.Register<TabsView, object?>(nameof(RightHeaderContent));

    public static readonly StyledProperty<bool> LeftHeaderContentDraggableProperty =
        AvaloniaProperty.Register<TabsView, bool>(nameof(LeftHeaderContentDraggable));
    
    public static readonly StyledProperty<bool> RightHeaderContentDraggableProperty =
        AvaloniaProperty.Register<TabsView, bool>(nameof(RightHeaderContentDraggable));

    public static readonly StyledProperty<InterTabController?> InterTabControllerProperty =
        AvaloniaProperty.Register<TabsView, InterTabController?>(nameof(InterTabController), InterTabController.Default);

    public static readonly StyledProperty<HorizontalAlignment> HorizontalContentAlignmentProperty =
        ContentControl.HorizontalContentAlignmentProperty.AddOwner<TabsView>();

    public static readonly StyledProperty<VerticalAlignment> VerticalContentAlignmentProperty =
        ContentControl.VerticalContentAlignmentProperty.AddOwner<TabsView>();
    
    #endregion

    #region Constructor

    public TabsView()
    {
        AddHandler(TabsViewItem.MiddleClick, ItemMiddleClick, handledEventsToo: true);
        AddHandler(TabsViewItem.DragStarted, ItemDragStarted, handledEventsToo: true);
        AddHandler(TabsViewItem.DragDelta, ItemDragDelta);
        AddHandler(TabsViewItem.DragCompleted, ItemDragCompleted, handledEventsToo: true);

        _tabsPanel = new TabsPanel(this)
        {
            ItemWidth = TabItemWidth,
            ItemOffset = AdjacentHeaderItemOffset
        };

        _tabsPanel.DragCompleted += TabsPanelOnDragCompleted;

        AddItemCommand = new SimpleActionCommand(_ => AddTabButtonClick?.Invoke(this, EventArgs.Empty));
        CloseItemCommand = new SimpleActionCommand(CloseItem);
    }

    private void ItemMiddleClick(object? sender, RoutedEventArgs e)
    {
        CloseItem(e.Source);
    }

    #endregion

    #region Public Properties
    
    public double AdjacentHeaderItemOffset
    {
        get => GetValue(AdjacentHeaderItemOffsetProperty);
        set => SetValue(AdjacentHeaderItemOffsetProperty, value);
    }

    public double TabItemWidth
    {
        get => GetValue(TabItemWidthProperty);
        set => SetValue(TabItemWidthProperty, value);
    }

    public bool ShowDefaultCloseButton
    {
        get => GetValue(ShowDefaultCloseButtonProperty);
        set => SetValue(ShowDefaultCloseButtonProperty, value);
    }

    public bool ShowDefaultAddButton
    {
        get => GetValue(ShowDefaultAddButtonProperty);
        set => SetValue(ShowDefaultAddButtonProperty, value);
    }

    public event EventHandler<TabsView, EventArgs>? AddTabButtonClick;

    public event EventHandler<TabsView, TabClosingEventArgs>? TabClosing;

    public event EventHandler<TabsView, TabClosedEventArgs>? TabClosed;

    /// <summary>
    /// Allows a first adjacent tabs to be fixed (no dragging, and default close button will not show).
    /// </summary>
    public int FixedHeaderCount
    {
        get => GetValue(FixedHeaderCountProperty);
        set => SetValue(FixedHeaderCountProperty, value);
    }

    public double LeftIndent
    {
        get => GetValue(LeftIndentProperty);
        set => SetValue(LeftIndentProperty, value);
    }

    public double RightIndent
    {
        get => GetValue(RightIndentProperty);
        set => SetValue(RightIndentProperty, value);
    }

    public ICommand AddItemCommand { get; }

    public ICommand CloseItemCommand { get; }

    public object? LeftContent
    {
        get => GetValue(LeftContentProperty);
        set => SetValue(LeftContentProperty, value);
    }

    public object? LeftHeaderContent
    {
        get => GetValue(LeftHeaderContentProperty);
        set => SetValue(LeftHeaderContentProperty, value);
    }
    
    public object? RightHeaderContent
    {
        get => GetValue(RightHeaderContentProperty);
        set => SetValue(RightHeaderContentProperty, value);
    }

    public bool LeftHeaderContentDraggable
    {
        get => GetValue(LeftHeaderContentDraggableProperty);
        set => SetValue(LeftHeaderContentDraggableProperty, value);
    }
    
    public bool RightHeaderContentDraggable
    {
        get => GetValue(RightHeaderContentDraggableProperty);
        set => SetValue(RightHeaderContentDraggableProperty, value);
    }

    /// <summary>
    /// Configuration for inter-tab (cross-window) dragging. Set to a non-null value to enable
    /// tearing tabs out to new windows and merging tabs between windows.
    /// </summary>
    public InterTabController? InterTabController
    {
        get => GetValue(InterTabControllerProperty);
        set => SetValue(InterTabControllerProperty, value);
    }

    public HorizontalAlignment HorizontalContentAlignment
    {
        get => GetValue(HorizontalContentAlignmentProperty);
        set => SetValue(HorizontalContentAlignmentProperty, value);
    }

    public VerticalAlignment VerticalContentAlignment
    {
        get => GetValue(VerticalContentAlignmentProperty);
        set => SetValue(VerticalContentAlignmentProperty, value);
    }

    public object? SelectedItem
    {
        get => _tabControl?.SelectedItem ?? SelectedPage;
        set => SelectItem(value);
    }

    public TabsViewItem? SelectedTabItem => _tabControl?.ContainerFromIndex(SelectedIndex) as TabsViewItem;
    
    #endregion

    #region Protected Methods

    protected override Type StyleKeyOverride => typeof(TabsView);

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.Handled || !IsKeyboardNavigationEnabled)
            return;

        // TabbedPage handles Ctrl+Tab without wrapping. Handle these gestures before it.
        if (e.Key is Key.Tab && e.KeyModifiers is KeyModifiers.Control or (KeyModifiers.Control | KeyModifiers.Shift))
        {
            e.Handled = MoveTabSelection(e.KeyModifiers == KeyModifiers.Control ? 1 : -1);
            return;
        }

        if (e.Key is Key.F4 && e.KeyModifiers == KeyModifiers.Control && ShowDefaultCloseButton &&
            SelectedTabItem is { IsEffectivelyEnabled: true } selected && selected.LogicalIndex >= FixedHeaderCount)
        {
            e.Handled = true;
            CloseItem(selected);
            return;
        }

        base.OnKeyDown(e);
    }

    private bool MoveTabSelection(int direction)
    {
        if (_tabControl is not { ItemCount: > 0 } tabControl)
            return false;

        var count = tabControl.ItemCount;
        var selected = tabControl.SelectedIndex;
        var index = selected < 0 && direction < 0 ? 0 : selected;
        for (var visited = 0; visited < count; visited++)
        {
            index = (index + count + direction) % count;
            if (index == selected)
                break;
            if (tabControl.ContainerFromIndex(index) is not TabsViewItem
                { IsEffectivelyEnabled: true, IsEffectivelyVisible: true, Focusable: true, IsTabStop: true } target)
                continue;

            tabControl.SetCurrentValue(SelectingItemsControl.SelectedIndexProperty, index);
            target.Focus(NavigationMethod.Directional);
            return true;
        }

        return false;
    }

    protected override void OnApplyTemplate(TemplateAppliedEventArgs e)
    {
        base.OnApplyTemplate(e);

        ConfigureTabControl(e.NameScope.Find<DragTabControl>("PART_TabControl"));
    }

    internal void OnTabControlTemplateApplied(DragTabControl tabControl, TemplateAppliedEventArgs e)
    {
        ConfigureTabControl(tabControl);
        SetWindowDragHandlers(false);
        _tabControlParts = e.NameScope;
        SetWindowDragHandlers(true);
    }

    private void ConfigureTabControl(DragTabControl? tabControl)
    {
        if (_tabControl == tabControl)
            return;

        SetWindowDragHandlers(false);
        _tabControlParts = null;
        _tabControl?.Owner = null;
        _tabControl = tabControl;
        if (tabControl is null)
            return;

        tabControl.Owner = this;
        tabControl.ItemsPanel = new FuncTemplate<Panel?>(() => _tabsPanel);
        tabControl.ApplyTemplate();
    }

    private void SetWindowDragHandlers(bool attach)
    {
        if (_tabControlParts is not { } parts)
            return;

        SetDragHandler(parts.Find<Rectangle>("PART_LeftDragWindowThumb"), attach);
        SetDragHandler(parts.Find<Rectangle>("PART_RightDragWindowThumb"), attach);
        SetDragHandler(parts.Find<Rectangle>("PART_MiddleDragWindowThumb"), attach);
        SetDragHandler(parts.Find<ContentPresenter>("PART_LeftHeaderContent"), attach && LeftHeaderContentDraggable);
        SetDragHandler(parts.Find<ContentPresenter>("PART_RightHeaderContent"), attach && RightHeaderContentDraggable);
    }

    private void SetDragHandler(Control? control, bool attach)
    {
        if (control is null)
            return;

        if (attach)
        {
            control.AddHandler(PointerPressedEvent, OnThumbBeginDrag, handledEventsToo: true);
            control.DoubleTapped += WindowDragThumbOnDoubleTapped;
        }
        else
        {
            control.RemoveHandler(PointerPressedEvent, OnThumbBeginDrag);
            control.DoubleTapped -= WindowDragThumbOnDoubleTapped;
        }
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);

        if (change.Property == AdjacentHeaderItemOffsetProperty)
        {
            _tabsPanel.ItemOffset = AdjacentHeaderItemOffset;
            _tabsPanel.InvalidateMeasure();
        }
        else if (change.Property == TabItemWidthProperty)
        {
            _tabsPanel.ItemWidth = TabItemWidth;
            _tabsPanel.InvalidateMeasure();
        }
        else if (change.Property == LeftHeaderContentDraggableProperty)
        {
            SetDragHandler(_tabControlParts?.Find<ContentPresenter>("PART_LeftHeaderContent"), LeftHeaderContentDraggable);
        }
        else if (change.Property == RightHeaderContentDraggableProperty)
        {
            SetDragHandler(_tabControlParts?.Find<ContentPresenter>("PART_RightHeaderContent"), RightHeaderContentDraggable);
        }
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        LoadedInstances.Add(this);
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        LoadedInstances.Remove(this);
        base.OnDetachedFromVisualTree(e);
    }

    #endregion

    private int ItemCount
    {
        get
        {
            if (_tabControl is not null)
                return _tabControl.ItemCount;

            var source = (IEnumerable?) ItemsSource ?? Pages;
            if (source is ICollection collection)
                return collection.Count;

            var count = 0;
            if (source is not null)
                foreach (var _ in source)
                    count++;

            return count;
        }
    }

    private IList? MutableItems =>
        ((IEnumerable?)ItemsSource ?? Pages) is IList { IsReadOnly: false, IsFixedSize: false } items ? items : null;

    private IList? GetTransferItems(object item) =>
        ItemsSource is null && item is not Page ? null : MutableItems;

    private IEnumerable<TabsViewItem> DragTabItems()
    {
        if (_tabControl is null)
            yield break;

        for (var i = 0; i < _tabControl.ItemCount; i++)
        {
            if (_tabControl.ContainerFromIndex(i) is TabsViewItem dragTabItem)
                yield return dragTabItem;
        }
    }

    private object? ItemFromContainer(TabsViewItem container) =>
        _tabControl?.ItemFromContainer(container);

    private TabsViewItem? ContainerFromItem(object item) =>
        _tabControl?.ContainerFromItem(item) as TabsViewItem;

    private bool TryRemoveItemForTransfer(object item, TabsViewItem? container, out int removedIndex)
    {
        removedIndex = IndexOfItem(item);
        if (removedIndex < 0 || MutableItems is not { } items)
            return false;

        ReleaseTransferredContainer(container);
        SelectTransferReplacement(item, removedIndex);

        items.Remove(item);
        return true;
    }

    private void SelectTransferReplacement(object item, int removedIndex)
    {
        if (!Equals(SelectedItem, item))
            return;

        if (ItemCount < 2)
        {
            _tabControl?.SelectedIndex = -1;
            return;
        }

        SelectedIndex = removedIndex >= ItemCount - 1
            ? removedIndex - 1
            : removedIndex + 1;
    }

    private static void ReleaseTransferredContainer(TabsViewItem? container)
    {
        if (container is null)
            return;

        container.ClearReusableContent();
        container.IsDragging = false;
        container.IsSiblingDragging = false;
        container.X = 0;
        container.Y = 0;
    }

    private int IndexOfItem(object? item)
    {
        if (item is null)
            return -1;

        if (_tabControl is { } tabControl)
            return tabControl.ItemsView.IndexOf(item);

        var source = (IEnumerable?) ItemsSource ?? Pages;
        if (source is IList list)
            return list.IndexOf(item);

        if (source is null)
            return -1;

        var index = 0;
        foreach (var candidate in source)
        {
            if (Equals(candidate, item))
                return index;

            index++;
        }

        return -1;
    }

    private void SelectItem(object? item)
    {
        if (_tabControl is not null)
        {
            _tabControl.SelectedItem = item;
            return;
        }

        SelectedIndex = IndexOfItem(item);
    }

    private void ItemDragStarted(object? sender, DragTabDragStartedEventArgs e)
    {
        if (ItemFromContainer(e.TabItem) is not { } item)
            return;

        _draggedItem = e.TabItem;
        e.Handled = true;
        _draggedItem.IsSelected = true;

        // Preserve the grab point in tab coordinates across windows and DPI changes.
        _dragStartPointerInTab = _draggedItem.DragThumb is { } thumb
            ? _draggedItem.PointToClient(thumb.LastScreenPosition)
            : new Rect(_draggedItem.Bounds.Size).Center;

        if (item is TabItem tabItem)
            tabItem.IsSelected = true;

        SelectedItem = item;
    }

    private void ItemDragDelta(object? sender, DragTabDragDeltaEventArgs e)
    {
        if (_draggedItem != e.TabItem)
            return;

        e.Handled = true;
        if (_floatingState is not null || _draggedItem.LogicalIndex < FixedHeaderCount || MutableItems is null)
            return;

        if (ItemCount < 2 && InterTabController is not null)
        {
            StartSingleTabWindowDrag(e);
            return;
        }

        if (!_draggedItem.IsDragging)
            SetDraggingItem(_draggedItem);

        _draggedItem.X += e.DragDeltaEventArgs.Vector.X;
        _draggedItem.Y += e.DragDeltaEventArgs.Vector.Y;

        if (InterTabController is { } controller && _draggedItem.DragThumb?.CapturedPointer is { } pointer)
            MonitorBreach(e.PointerScreenPosition, controller, pointer);

        Dispatcher.UIThread.Post(_tabsPanel.InvalidateMeasure, DispatcherPriority.Loaded);
    }

    private void ItemDragCompleted(object? sender, DragTabDragCompletedEventArgs e)
    {
        if (_draggedItem != e.TabItem)
            return;

        if (_floatingState is not null)
        {
            // Capture moved from the thumb to this view; the drag is still active.
            e.Handled = true;
            return;
        }

        if (_draggedItem.IsDragging)
            SetDraggingItem(null);
        else
            _draggedItem = null;
        Dispatcher.UIThread.Post(_tabsPanel.InvalidateMeasure, DispatcherPriority.Loaded);
    }

    private void SetDraggingItem(TabsViewItem? draggedItem)
    {
        foreach (var item in DragTabItems())
        {
            item.IsDragging = item == draggedItem;
            item.IsSiblingDragging = draggedItem is not null && item != draggedItem;
        }
    }

    private void TabsPanelOnDragCompleted()
    {
        MoveTabModelsIfNeeded();

        _draggedItem = null;
    }

    private void MoveTabModelsIfNeeded()
    {
        if (_draggedItem is not { } draggedItem || ItemFromContainer(draggedItem) is not { } item)
            return;
        if (MutableItems is not { } list)
            return;
        if (draggedItem.LogicalIndex == list.IndexOf(item))
            return;
        list.Remove(item);
        list.Insert(int.Min(draggedItem.LogicalIndex, list.Count), item);

        SelectedItem = item;

        var i = 0;

        foreach (var dragTabItem in DragTabItems())
        {
            dragTabItem.LogicalIndex = i;
            i++;
        }
    }

    private void OnThumbBeginDrag(object? sender, PointerPressedEventArgs e)
    {
        var topLevel = TopLevel.GetTopLevel(this);
        if (topLevel is not Window window)
            return;
        var currentPoint = e.GetCurrentPoint(this);
        if (currentPoint.Properties.IsLeftButtonPressed ||
            currentPoint.Pointer.Type is PointerType.Touch)
        {
            window.BeginMoveDrag(e);
        }
    }

    private void WindowDragThumbOnDoubleTapped(object? sender, RoutedEventArgs e)
    {
        var window = this.FindLogicalAncestorOfType<Window>();

        window?.RestoreWindow();
    }

    private void CloseItem(object? tabItemSource)
    {
        ArgumentNullException.ThrowIfNull(tabItemSource);

        if (tabItemSource is not TabsViewItem container || ItemFromContainer(container) is not { } item)
            return;

        var closing = new TabClosingEventArgs(item, container);
        TabClosing?.Invoke(this, closing);
        if (closing.Cancel || MutableItems is not { } items)
            return;

        var index = items.IndexOf(item);
        if (index < 0)
            return;

        var wasSelected = SelectedItem == item;
        items.RemoveAt(index);
        TabClosed?.Invoke(this, new TabClosedEventArgs(item, container));
        if (ItemCount == 0)
            this.FindLogicalAncestorOfType<Window>()?.Close();
        else if (wasSelected)
            SelectedIndex = int.Min(index, ItemCount - 1);
    }

    #region Inter-Tab Drag Support

    /// <summary>
    /// Checks whether the pointer's screen position (<paramref name="screenPoint"/>)
    /// is inside this <see cref="TabsView"/>'s tab header row area.
    /// Uses the TopPanel's full bounds so that empty space in the tab strip is also a valid drop zone.
    /// </summary>
    internal bool IsPointInTabHeaderArea(PixelPoint screenPoint)
    {
        if (!IsEffectivelyVisible || !IsEffectivelyEnabled || !IsArrangeValid)
            return false;

        return TryGetPointInHeaderArea(screenPoint, out var point, out var headerArea)
            && point.X >= 0
            && point.X <= headerArea.Bounds.Width
            && point.Y >= 0
            && point.Y <= headerArea.Bounds.Height;
    }

    private bool IsPointOutsideTabHeaderArea(PixelPoint screenPoint, double horizontalGrace, double verticalGrace)
    {
        return TryGetPointInHeaderArea(screenPoint, out var point, out var headerArea)
            && (point.X < -horizontalGrace
                || point.X > headerArea.Bounds.Width + horizontalGrace
                || point.Y < -verticalGrace
                || point.Y > headerArea.Bounds.Height + verticalGrace);
    }

    private bool TryGetPointInHeaderArea(PixelPoint screenPoint, out Point point, out Control headerArea)
    {
        headerArea = _tabsPanel.FindAncestorOfType<TopPanel>() as Control ?? _tabsPanel;
        if (!headerArea.IsArrangeValid || !headerArea.IsAttachedToVisualTree())
        {
            point = default;
            return false;
        }

        point = headerArea.PointToClient(screenPoint);
        return true;
    }

    /// <summary>
    /// When only one tab remains, dragging it moves the entire window.
    /// This allows the user to merge a single-tab window into another window
    /// by dragging it over the target's tab header area.
    /// </summary>
    private void StartSingleTabWindowDrag(DragTabDragDeltaEventArgs e)
    {
        if (TopLevel.GetTopLevel(this) is not Window sourceWindow)
            return;

        if (_draggedItem?.DragThumb?.CapturedPointer is not { } pointer ||
            ItemFromContainer(_draggedItem) is not { } item)
            return;

        var dragOffset = e.PointerScreenPosition - sourceWindow.Position;

        // Transferring capture synchronously raises DragCompleted on the thumb.
        _floatingState = new FloatingDragState(sourceWindow, this, item, dragOffset);

        CaptureDrag(pointer);
        _draggedItem = null;
    }

    /// <summary>
    /// Tears off a tab outside the configured grace area. After a merge this view
    /// already has capture; otherwise it takes over from the thumb.
    /// </summary>
    private void MonitorBreach(PixelPoint cursorScreen, InterTabController controller, IPointer pointer)
    {
        if (ItemCount < 2)
            return; // Don't tear off the last tab; single-tab windows use native window drag.

        if (!IsPointOutsideTabHeaderArea(
                cursorScreen,
                controller.HorizontalPopoutGrace,
                controller.VerticalPopoutGrace))
            return;

        if (TopLevel.GetTopLevel(this) is not Window sourceWindow || _draggedItem is not { } draggedItem ||
            ItemFromContainer(draggedItem) is not { } item)
            return;

        // The torn-off tab starts at the panel origin. Keep the offset in screen pixels.
        var dragOffset = _tabsPanel.PointToScreen(_dragStartPointerInTab) - sourceWindow.Position;

        double newWidth, newHeight;
        if (sourceWindow.WindowState is WindowState.Maximized)
        {
            newWidth = double.Min(800, sourceWindow.Bounds.Width);
            newHeight = double.Min(600, sourceWindow.Bounds.Height);
        }
        else
        {
            newWidth = sourceWindow.Width;
            newHeight = sourceWindow.Height;
        }

        TabsHost host;
        try
        {
            host = controller.InterTabClient.GetNewHost(controller, new TabsHost(sourceWindow, this));
        }
        catch
        {
            return; // A custom client may be unable to create a window.
        }

        var (floatingWindow, floatingTabsControl) = host;
        if (floatingWindow == sourceWindow || floatingTabsControl == this)
            return;

        if (floatingTabsControl.GetTransferItems(item) is not { } hostItems)
        {
            floatingWindow.Close();
            return;
        }

        // A fresh view has a non-null default controller. Keep explicit host settings.
        if (!floatingTabsControl.IsSet(InterTabControllerProperty))
        {
            floatingTabsControl.SetCurrentValue(InterTabControllerProperty, new InterTabController
            {
                InterTabClient = controller.InterTabClient,
                Partition = controller.Partition,
                HorizontalPopoutGrace = controller.HorizontalPopoutGrace,
                VerticalPopoutGrace = controller.VerticalPopoutGrace
            });
        }

        floatingWindow.Width = newWidth;
        floatingWindow.Height = newHeight;
        floatingWindow.WindowStartupLocation = WindowStartupLocation.Manual;
        floatingWindow.Position = cursorScreen - dragOffset;

        // ItemDragCompleted must see the floating state during capture transfer.
        _floatingState = new FloatingDragState(floatingWindow, floatingTabsControl, item, dragOffset);

        CaptureDrag(pointer);

        // Release the old presenters before the page is inserted into a different TabControl.
        if (!TryRemoveItemForTransfer(item, draggedItem, out var removedIndex))
        {
            _floatingState = null;
            pointer.Capture(null);
            floatingWindow.Close();
            return;
        }

        _draggedItem = null;
        SetDraggingItem(null);

        // Handle source remaining tabs selection (or close if empty)
        HandleSourceEmptied(removedIndex);

        // Show the floating window and add the item after layout is ready
        floatingWindow.Show();

        // Force source layout recalculation for remaining tabs
        InvalidateTabLayout();

        Dispatcher.UIThread.Post(() =>
        {
            hostItems.Add(item);
            floatingTabsControl.SelectedItem = item;
            floatingTabsControl.InvalidateTabLayout();
        }, DispatcherPriority.Loaded);
    }

    /// <summary>
    /// Tracks the floating window position while the pointer is captured to this TabsControl.
    /// When the floating window enters another TabsControl's tab header area, immediately
    /// merges the tab into the target and transfers drag control there.
    /// </summary>
    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);

        if (e.Pointer != _capturedPointer)
            return;

        if (_floatingState is { } state)
            HandleFloatingPointerMoved(e, state);
        else if (_draggedItem is { IsDragging: true })
            HandleMergedDragPointerMoved(e);
    }

    private void HandleFloatingPointerMoved(PointerEventArgs e, FloatingDragState state)
    {
        var cursorScreen = this.PointToScreen(e.GetPosition(this));
        state.Window.Position = cursorScreen - state.DragOffset;
        if (InterTabController is not { } controller)
            return;

        var target = FindReentryTarget(cursorScreen, controller.Partition, state.Tabs, state.Item);
        if (target is null)
            return;

        var pointer = e.Pointer;
        var grab = _dragStartPointerInTab;
        pointer.Capture(null);

        // Defer the transfer across layout managers. Recheck the target before
        // removing the page; the window may have closed while the work was queued.
        Dispatcher.UIThread.Post(() =>
        {
            if (TopLevel.GetTopLevel(target) is not Window { IsVisible: true } targetWindow ||
                target.InterTabController is not { } destination || destination.Partition != controller.Partition ||
                target.GetTransferItems(state.Item) is not { } items ||
                !state.Tabs.TryRemoveItemForTransfer(state.Item, state.Tabs.ContainerFromItem(state.Item), out _))
                return;

            targetWindow.Activate();
            target.ReceiveMergedItemDrag(items, state.Item, pointer, cursorScreen, grab);
            if (state.Window != targetWindow && state.Tabs.ItemCount == 0)
                state.Window.Close();
        }, DispatcherPriority.Loaded);
    }

    /// <summary>
    /// Handles pointer movement during a continued drag after merge.
    /// Moves the dragged tab horizontally and checks for re-tear-off.
    /// </summary>
    private void HandleMergedDragPointerMoved(PointerEventArgs e)
    {
        _draggedItem!.X = e.GetPosition(_tabsPanel).X - _dragStartPointerInTab.X;
        if (InterTabController is { } controller)
            MonitorBreach(this.PointToScreen(e.GetPosition(this)), controller, e.Pointer);

        Dispatcher.UIThread.Post(_tabsPanel.InvalidateMeasure, DispatcherPriority.Loaded);
    }

    /// <summary>
    /// Completes the floating drag when the pointer is released.
    /// The floating window stays as a new independent window (merge happens
    /// immediately in <see cref="OnPointerMoved"/> when entering a target).
    /// </summary>
    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);

        if (e.Pointer == _capturedPointer)
        {
            e.Handled = true;
            e.Pointer.Capture(null);
        }
    }

    private void CaptureDrag(IPointer pointer)
    {
        if (pointer.Captured != this)
            pointer.Capture(this);
        _capturedPointer = pointer;
    }

    /// <summary>
    /// Both release and unexpected capture loss finish a continued drag.
    /// A torn-off window keeps its tab.
    /// </summary>
    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
    {
        base.OnPointerCaptureLost(e);

        // A descendant thumb also reports capture loss here, before DragCompleted.
        if (_capturedPointer != e.Pointer)
            return;

        _capturedPointer = null;
        _floatingState = null;
        if (_draggedItem is { IsDragging: true })
        {
            SetDraggingItem(null);
            Dispatcher.UIThread.Post(_tabsPanel.InvalidateMeasure, DispatcherPriority.Loaded);
        }
    }

    /// <summary>
    /// Accepts a merged tab item and continues dragging it within this <see cref="TabsView"/>.
    /// The pointer is captured to this control, and <see cref="OnPointerMoved"/> /
    /// <see cref="OnPointerReleased"/> handle the ongoing drag (including re-tear-off via MonitorBreach).
    /// </summary>
    private void ReceiveMergedItemDrag(IList items, object item, IPointer pointer, PixelPoint cursorScreen, Point pointerInTab)
    {
        _dragStartPointerInTab = pointerInTab;
        var insertIndex = CalculateInsertIndex(_tabsPanel.PointToClient(cursorScreen).X);
        items.Insert(insertIndex, item);
        SelectedItem = item;

        // Adding a tab can shrink the whole strip. Resolve its container after reflow.
        InvalidateTabLayout();
        UpdateLayout();
        if (ContainerFromItem(item) is not { } container)
            return;

        container.X = _tabsPanel.PointToClient(cursorScreen).X - pointerInTab.X;
        _draggedItem = container;
        container.IsSelected = true;
        SetDraggingItem(container);
        CaptureDrag(pointer);
        Dispatcher.UIThread.Post(_tabsPanel.InvalidateMeasure, DispatcherPriority.Loaded);
    }

    /// <summary>
    /// Calculates the insertion index for a tab being merged, based on the cursor's
    /// horizontal position within the <see cref="TabsPanel"/>.
    /// </summary>
    private int CalculateInsertIndex(double cursorXInPanel)
    {
        var index = 0;
        foreach (var di in DragTabItems())
        {
            var tabMid = di.X + (di.Bounds.Width / 2);
            if (cursorXInPanel > tabMid)
                index = di.LogicalIndex + 1;
        }
        return int.Max(index, int.Min(FixedHeaderCount, ItemCount));
    }

    /// <summary>
    /// Finds a <see cref="TabsView"/> instance (in any window) whose tab header area
    /// contains the given screen point and belongs to the same partition.
    /// </summary>
    private static TabsView? FindReentryTarget(PixelPoint screenPoint, string? partition, TabsView exclude, object item)
    {
        foreach (var target in LoadedInstances)
        {
            if (target == exclude || target.InterTabController is not { } controller || controller.Partition != partition ||
                target.GetTransferItems(item) is null)
                continue;

            if (target.IsPointInTabHeaderArea(screenPoint))
                return target;
        }

        return null;
    }

    /// <summary>
    /// Handles the scenario where the source <see cref="TabsView"/> becomes empty after a tab transfer.
    /// </summary>
    private void HandleSourceEmptied(int removedIndex)
    {
        if (ItemCount > 0)
        {
            SelectedIndex = removedIndex >= 0 && removedIndex < ItemCount
                ? removedIndex
                : ItemCount - 1;
            return;
        }

        if (TopLevel.GetTopLevel(this) is not Window window)
            return;

        Dispatcher.UIThread.Post(window.Close);
    }

    /// <summary>
    /// Forces the TabsPanel and its TopPanel ancestor to re-measure and re-arrange.
    /// Called after inter-tab item operations to ensure correct tab widths.
    /// </summary>
    private void InvalidateTabLayout()
    {
        _tabsPanel.InvalidateMeasure();
        if (_tabsPanel.Parent is Layoutable presenter)
        {
            presenter.InvalidateMeasure();
            if (presenter.Parent is Layoutable topPanel)
                topPanel.InvalidateMeasure();
        }
    }

    // The source retains pointer capture while the floating window follows it.
    private sealed record FloatingDragState(Window Window, TabsView Tabs, object Item, PixelPoint DragOffset);

    #endregion
}
