using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Input.Raw;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using ComposeAnimation;
using Xunit;

namespace TabView.Avalonia.Tests;

public class TabDragTests
{
    [AvaloniaTheory]
    [InlineData(Demo.DemoTheme.Fluent, false)]
    [InlineData(Demo.DemoTheme.Fluent, true)]
    [InlineData(Demo.DemoTheme.Fluent2, false)]
    [InlineData(Demo.DemoTheme.Fluent2, true)]
    [InlineData(Demo.DemoTheme.Material3, false)]
    [InlineData(Demo.DemoTheme.Material3, true)]
    public void HeaderDragKeepsCaptureOutsideTheTabAndCanTearOffAndMerge(Demo.DemoTheme theme, bool selected)
    {
        var app = Assert.IsType<Demo.App>(Application.Current);
        app.SetTheme(theme);
        var client = new RecordingInterTabClient();
        var tabs = CreateTabs();
        tabs.InterTabController = new InterTabController
        {
            InterTabClient = client,
            Partition = Guid.NewGuid().ToString()
        };
        var editor = new TextBox { Text = "Keep this page through tear-off and merge" };
        var page = new ContentPage
        {
            Header = "Drag this document",
            Icon = new Border { Width = 16, Height = 16, Background = Brushes.Red },
            Content = editor
        };
        var pages = Assert.IsAssignableFrom<IList<Page>>(tabs.Pages);
        pages.Add(new ContentPage { Header = "First" });
        pages.Add(page);
        pages.Add(new ContentPage { Header = "Last" });
        tabs.SelectedIndex = selected ? 1 : 0;
        var window = CreateWindow(tabs);
        window.Show();
        Flush(window);
        try
        {
            var item = tabs.GetVisualDescendants().OfType<TabsViewItem>().Single(i => i.LogicalIndex == 1);
            var grab = item.TranslatePoint(new Point(item.Bounds.Width / 2, item.Bounds.Height / 2), window)!.Value;
            window.MouseMove(grab);
            window.MouseDown(grab, MouseButton.Left);
            Assert.Same(page, tabs.SelectedPage);

            // Leave the tab before crossing the strip's tear-off grace distance.
            // A clickable feedback layer must not cancel the thumb's capture here.
            window.MouseMove(grab + new Vector(10, 30), RawInputModifiers.LeftMouseButton);
            Flush(window);
            Assert.True(item.IsDragging, "The header must retain its drag gesture outside the tab bounds.");
            Assert.Empty(client.Hosts);

            window.MouseMove(grab + new Vector(10, 140), RawInputModifiers.LeftMouseButton);
            Flush(window);
            var floating = Assert.Single(client.Hosts);
            Flush(floating.Window);
            Assert.Equal(2, pages.Count);
            Assert.Same(page, Assert.Single(floating.TabsControl.Pages!));
            Assert.Equal(tabs.InterTabController.Partition, floating.TabsControl.InterTabController?.Partition);
            Assert.Same(editor, page.Content);

            // The source retains capture while the floating window follows the pointer.
            var reentry = new Point(100, grab.Y);
            window.MouseMove(reentry, RawInputModifiers.LeftMouseButton);
            Flush(window);
            Assert.Equal(3, pages.Count);
            Assert.Same(page, tabs.SelectedPage);
            Assert.False(floating.Window.IsVisible);
            window.MouseUp(reentry, MouseButton.Left);
            Flush(window);
            Assert.All(tabs.GetVisualDescendants().OfType<TabsViewItem>(), i => Assert.False(i.IsDragging));
            Assert.Same(editor, page.Content);
            Assert.Equal("Keep this page through tear-off and merge", editor.Text);

            // After merging, start another drag over the icon and reorder the same page.
            var merged = tabs.SelectedTabItem!;
            var iconGrab = merged.TranslatePoint(new Point(24, merged.Bounds.Height / 2), window)!.Value;
            var lastTab = new Point(merged.Bounds.Width * 2.5, iconGrab.Y);
            window.MouseMove(iconGrab);
            window.MouseDown(iconGrab, MouseButton.Left);
            window.MouseMove(lastTab, RawInputModifiers.LeftMouseButton);
            Flush(window);
            window.MouseUp(lastTab, MouseButton.Left);
            Flush(window);
            Assert.Same(page, pages[^1]);
            Assert.Same(editor, page.Content);
        }
        finally
        {
            foreach (var host in client.Hosts) host.Window.Close();
            window.Close();
            app.SetTheme(Demo.DemoTheme.Fluent2);
        }
    }

    [AvaloniaFact]
    public void MergeReturnsOnlyTheTornOffPageFromAPopulatedHost()
    {
        var client = new RecordingInterTabClient();
        var tabs = CreateTabs();
        tabs.InterTabController = new InterTabController { InterTabClient = client };
        var pages = Assert.IsAssignableFrom<IList<Page>>(tabs.Pages);
        var page = new ContentPage { Header = "Dragged" };
        pages.Add(page);
        pages.Add(new ContentPage { Header = "Other" });
        var window = CreateWindow(tabs);
        window.Show();
        try
        {
            Flush(window);
            var grab = tabs.SelectedTabItem!.TranslatePoint(new Point(40, 16), window)!.Value;
            window.MouseDown(grab, MouseButton.Left);
            window.MouseMove(grab + new Vector(0, 140), RawInputModifiers.LeftMouseButton);
            Flush(window);
            var host = Assert.Single(client.Hosts);
            var home = new ContentPage { Header = "Home" };
            var hostPages = Assert.IsAssignableFrom<IList<Page>>(host.TabsControl.Pages);
            hostPages.Insert(0, home);
            Flush(host.Window);
            window.MouseMove(grab, RawInputModifiers.LeftMouseButton);
            Flush(window);
            Assert.Same(page, tabs.SelectedPage);
            Assert.Same(home, Assert.Single(hostPages));
            Assert.True(host.Window.IsVisible);

            // The merged view owns capture now, so the same gesture can tear off again.
            var outside = grab + new Vector(0, 200);
            window.MouseMove(outside, RawInputModifiers.LeftMouseButton);
            Flush(window);
            window.MouseUp(outside, MouseButton.Left);
            Flush(window);
            Assert.Equal(2, client.Hosts.Count);
            Assert.Same(page, Assert.Single(client.Hosts[1].TabsControl.Pages!));
            Assert.DoesNotContain(page, pages);
        }
        finally
        {
            foreach (var host in client.Hosts) host.Window.Close();
            window.Close();
        }
    }

    [AvaloniaFact]
    public void SingleTabMergeRespectsFixedHeadersAndEndsOnCaptureLoss()
    {
        var source = CreateTabs();
        var target = CreateTabs();
        var page = new ContentPage { Header = "Dragged" };
        var pinned = new ContentPage { Header = "Pinned" };
        Assert.IsAssignableFrom<IList<Page>>(source.Pages).Add(page);
        var pages = Assert.IsAssignableFrom<IList<Page>>(target.Pages);
        pages.Add(pinned);
        target.FixedHeaderCount = 1;
        target.InterTabController = null;
        var sourceWindow = CreateWindow(source);
        var targetWindow = CreateWindow(target);
        sourceWindow.Show();
        targetWindow.Show();
        try
        {
            Flush(sourceWindow);
            Flush(targetWindow);
            IPointer? pointer = null;
            source.AddHandler(InputElement.PointerPressedEvent, (_, e) => pointer = e.Pointer, handledEventsToo: true);
            var grab = source.SelectedTabItem!.TranslatePoint(new Point(40, 16), sourceWindow)!.Value;
            var drop = target.SelectedTabItem!.PointToScreen(new Point(10, 16));
            sourceWindow.MouseDown(grab, MouseButton.Left);
            sourceWindow.MouseMove(grab + new Vector(0, 60), RawInputModifiers.LeftMouseButton);
            sourceWindow.MouseMove(sourceWindow.PointToClient(drop), RawInputModifiers.LeftMouseButton);
            Flush(targetWindow);
            Assert.Same(pinned, Assert.Single(pages));

            target.InterTabController = new InterTabController();
            sourceWindow.MouseMove(sourceWindow.PointToClient(drop), RawInputModifiers.LeftMouseButton);
            Flush(targetWindow);

            Assert.Same(page, target.SelectedPage);
            Assert.False(sourceWindow.IsVisible);
            Assert.True(target.SelectedTabItem!.IsDragging);
            Assert.Same(target, pointer!.Captured);
            pointer.Capture(null);
            Flush(targetWindow);
            Assert.All(target.GetVisualDescendants().OfType<TabsViewItem>(), item =>
            {
                Assert.False(item.IsDragging);
                Assert.False(item.IsSiblingDragging);
            });
            Assert.Equal([pinned, page], pages);
        }
        finally
        {
            sourceWindow.Close();
            targetWindow.Close();
        }
    }

    [AvaloniaFact]
    public void ReadOnlyItemsCannotBeRemovedOrTornOff()
    {
        var client = new RecordingInterTabClient();
        var tabs = CreateTabs();
        tabs.InterTabController = new InterTabController { InterTabClient = client };
        var page = new ContentPage { Header = "First" };
        tabs.ItemsSource = Array.AsReadOnly(new[] { page, new ContentPage { Header = "Second" } });
        var window = CreateWindow(tabs);
        window.Show();
        try
        {
            Flush(window);
            var item = tabs.SelectedTabItem!;
            tabs.CloseItemCommand.Execute(item);
            var grab = item.TranslatePoint(new Point(40, 16), window)!.Value;
            var outside = grab + new Vector(0, 140);
            window.MouseDown(grab, MouseButton.Left);
            window.MouseMove(outside, RawInputModifiers.LeftMouseButton);
            window.MouseUp(outside, MouseButton.Left);
            Flush(window);
            Assert.Empty(client.Hosts);
            Assert.Same(page, tabs.SelectedItem);
            Assert.Equal("First", item.Header);
        }
        finally
        {
            foreach (var host in client.Hosts) host.Window.Close();
            window.Close();
        }
    }

    [AvaloniaFact]
    public void ReplacingTheItemTemplateDisconnectsTheOldDragThumb()
    {
        var tabs = CreateTabs();
        Assert.IsAssignableFrom<IList<Page>>(tabs.Pages).Add(new ContentPage { Header = "Document" });
        var window = CreateWindow(tabs);
        window.Show();
        try
        {
            Flush(window);
            var item = tabs.SelectedTabItem!;
            var thumb = item.GetVisualDescendants().OfType<LeftPressedThumb>().Single();
            item.Template = new FuncControlTemplate<TabsViewItem>((_, _) => new Border());
            item.ApplyTemplate();
            var started = false;
            item.AddHandler(TabsViewItem.DragStarted, (_, _) => started = true);
            thumb.RaiseEvent(new VectorEventArgs { RoutedEvent = LeftPressedThumb.DragStartedEvent });
            Assert.False(started);
        }
        finally { window.Close(); }
    }

    private static TabsView CreateTabs() => new() { RightIndent = 0, ShowDefaultAddButton = false };

    private static Window CreateWindow(TabsView tabs)
    {
        var window = new Window { Width = 900, Height = 300 };
        AnimationScope.Initialize(window);
        window.Content = tabs;
        return window;
    }

    private sealed class RecordingInterTabClient : IInterTabClient
    {
        public List<TabsHost> Hosts { get; } = [];

        public TabsHost GetNewHost(InterTabController controller, TabsHost host)
        {
            var tabs = CreateTabs();
            var result = new TabsHost(CreateWindow(tabs), tabs);
            Hosts.Add(result);
            return result;
        }
    }

    private static void Flush(Window window)
    {
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
    }
}
