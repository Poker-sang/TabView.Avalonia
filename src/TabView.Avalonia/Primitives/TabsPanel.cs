using System;
using System.Collections.Generic;
using System.Linq;

namespace TabView.Avalonia.Primitives;

public class TabsPanel(TabsView tabsControl) : Panel
{
    #region Private Fields

    private readonly Dictionary<TabsViewItem, LocationInfo> _itemsLocations = [];
    private double _itemWidth;
    private readonly Dictionary<TabsViewItem, double> _activeStoryboardTargetLocations = [];
    private TabsViewItem? _dragItem;
    
    #endregion

    public event Action? DragCompleted;

    #region Public Properties

    public double ItemWidth { get; internal set; }

    public double ItemOffset { get; internal set; }
    
    #endregion

    #region Protected Methods
    
    protected override Size MeasureOverride(Size availableSize)
    {
        var draggedItem = GetDragItem();
        if (draggedItem is null)
            _itemWidth = GetAvailableWidth(availableSize);

        var itemSize = new Size(_itemWidth, availableSize.Height);
        var height = 0d;
        foreach (var item in Children)
        {
            item.Measure(itemSize);
            height = double.Max(height, item.DesiredSize.Height);
        }

        var width = Children.Count * _itemWidth + int.Max(0, Children.Count - 1) * ItemOffset;
        if (draggedItem is not null)
            width = double.Max(width, draggedItem.X + _itemWidth);

        return new Size(double.Max(0, width), height);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        UpdateTabSeparators();
        var draggedItem = GetDragItem();
            
        if (_dragItem is not null && draggedItem is null)
        {
            var oldDragItem = _dragItem;
            _dragItem = null;
                
            return Children.Contains(oldDragItem)
                ? DragCompletedArrangeImpl(oldDragItem, finalSize)
                : ArrangeImpl(finalSize);
        }
            
        _dragItem = draggedItem;
            
        return draggedItem is not null
            ? DragArrangeImpl(draggedItem, finalSize) 
            : ArrangeImpl(finalSize);
    }
        
    #endregion

    internal void UpdateTabSeparators()
    {
        // WinUI hides both sides of a hovered/selected tab, and the trailing divider.
        for (var i = 0; i < Children.Count; i++)
        {
            if (Children[i] is not TabsViewItem item)
                continue;
            var next = i + 1 < Children.Count ? Children[i + 1] as TabsViewItem : null;
            item.SetSeparatorHidden(next is null || item.IsSelected || item.IsPointerOver || item.IsDragging ||
                next.IsSelected || next.IsPointerOver || next.IsDragging);
        }
    }

    private Size ArrangeImpl(Size finalSize)
    {
        double x = 0;
        var z = ZIndexes.NonSelected;
        var logicalIndex = 0;

        _itemsLocations.Clear();
            
        foreach (var child in Children)
        {
            if (child is not TabsViewItem tabItem)
                continue;

            tabItem.ZIndex = tabItem.IsSelected ? ZIndexes.Selected : --z;
            tabItem.LogicalIndex = logicalIndex++;
            
            SetLocation(tabItem, x, _itemWidth);
                
            _itemsLocations.Add(tabItem, GetLocationInfo(tabItem));

            x += _itemWidth + ItemOffset;
        }

        return finalSize;
    }

    private Size DragArrangeImpl(TabsViewItem dragItem, Size finalSize)
    {
        var stride = _itemWidth + ItemOffset;
        var minX = int.Clamp(tabsControl.FixedHeaderCount, 0, Children.Count - 1) * stride;
        dragItem.X = double.Clamp(dragItem.X, minX, double.Max(minX, finalSize.Width - _itemWidth));
        SetLocation(dragItem, dragItem.X, _itemWidth);

        var x = 0d;
        foreach (var location in GetLocations(Children.OfType<TabsViewItem>(), dragItem))
        {
            var item = location.Item;
            if (item != dragItem && item.LogicalIndex >= tabsControl.FixedHeaderCount)
                SendToLocation(item, x, _itemWidth);
            x += stride;
        }

        return finalSize;
    }

    private Size DragCompletedArrangeImpl(TabsViewItem dragItem, Size finalSize)
    {
        var dragItemsLocations = GetLocations(Children.OfType<TabsViewItem>(), dragItem);
            
        var currentCoord = 0.0;
        var z = ZIndexes.NonSelected;
        var logicalIndex = 0;

        foreach (var location in dragItemsLocations)
        {
            var item = location.Item;

            SetLocation(item, currentCoord, _itemWidth);
            currentCoord += _itemWidth + ItemOffset;
            item.ZIndex = --z;
            item.LogicalIndex = logicalIndex++;
        }

        dragItem.ZIndex = ZIndexes.Selected;
        
        DragCompleted?.Invoke();
            
        return finalSize;
    }

    private double GetAvailableWidth(Size availableSize)
    {
        var tabsCount = Children.Count;

        if (tabsCount == 0)
            return 0;

        var itemWidth = availableSize.Width / tabsCount - ItemOffset * (tabsCount - 1) / tabsCount;

        return double.Max(0, double.Min(ItemWidth, itemWidth));
    }

    private IEnumerable<LocationInfo> GetLocations(IEnumerable<TabsViewItem> allItems, TabsViewItem dragItem)
    {
        double OrderSelector(LocationInfo loc)
        {
            if (Equals(loc.Item, dragItem))
            {
                if (!_itemsLocations.TryGetValue(dragItem, out var dragItemInfo))
                    return loc.Start;
                    
                return loc.Start > dragItemInfo.Start ? loc.End : loc.Start;
            }

            return _itemsLocations.TryGetValue(loc.Item, out var itemInfo) ? itemInfo.Mid : loc.Start;
        }

        var currentLocations = allItems
            .Select(GetLocationInfo)
            .OrderBy(OrderSelector);

        return currentLocations;
    }

    private async void SendToLocation(TabsViewItem item, double location, double width)
    {
        if (_activeStoryboardTargetLocations.ContainsKey(item))
        {
            SetLocation(item, item.X, width);
            return;
        }
        
        if (double.Abs(item.X - location) < 1.0)
            return;
        
        _activeStoryboardTargetLocations[item] = location;

        const int animDuration = 200;

        var animation = new Animation
        {
            Easing = new CubicEaseOut(),
            Duration = TimeSpan.FromMilliseconds(animDuration),
            PlaybackDirection = PlaybackDirection.Normal,
            FillMode = FillMode.None,
            Children =
            {
                new KeyFrame
                {
                    KeyTime = TimeSpan.FromMilliseconds(animDuration),
                    Setters =
                    {
                        new Setter(TabsViewItem.XProperty, location)
                    }
                }
            }
        };
            
        await animation.RunAsync(item);

        SetLocation(item, location, width);
            
        _activeStoryboardTargetLocations.Remove(item);
    }

    private static void SetLocation(TabsViewItem dragTabItem, double x, double width)
    {
        const double y = 0;

        dragTabItem.X = x;
        dragTabItem.Y = y;

        dragTabItem.Arrange(new Rect(new Point(x, y), new Size(width, dragTabItem.DesiredSize.Height)));
    }

    private LocationInfo GetLocationInfo(TabsViewItem item)
    {
        var size = item.Bounds.Width;
            
        if (!_activeStoryboardTargetLocations.TryGetValue(item, out var startLocation))
            startLocation = item.X;
            
        var midLocation = startLocation + size / 2;
        var endLocation = startLocation + size;

        return new LocationInfo(item, startLocation, midLocation, endLocation);
    }

    private TabsViewItem? GetDragItem() => (TabsViewItem?)Children.FirstOrDefault(c => c is TabsViewItem
    {
        IsDragging: true
    });

    #region Private Structs

    private readonly record struct LocationInfo(TabsViewItem Item, double Start, double Mid, double End);

    #endregion
}
