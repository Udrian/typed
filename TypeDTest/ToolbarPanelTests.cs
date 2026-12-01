using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Media;
using TypeD.Helpers;
using TypeD.View;

namespace TypeDTest;

[Collection("Avalonia")]
public class ToolbarPanelTests
{
    [Fact]
    public async Task RowsWrapAndHiddenGroupsKeepTheirSavedRow()
    {
        await AvaloniaTestSession.Run(() =>
        {
            var panel = new ToolbarPanel();
            var first = new Border { Tag = "first", Width = 80, Height = 20 };
            var hidden = new Border { Tag = "hidden", Width = 80, Height = 20, IsVisible = false };
            var last = new Border { Tag = "last", Width = 80, Height = 20 };
            panel.Children.Add(first);
            panel.Children.Add(hidden);
            panel.Children.Add(last);
            panel.SetRows(new Dictionary<string, int> { ["first"] = 0, ["hidden"] = 1, ["last"] = 1 });
            Layout(panel, 200);
            Assert.Equal(0, first.Bounds.Y);
            Assert.Equal(20, last.Bounds.Y);

            hidden.IsVisible = true;
            Layout(panel, 100);
            Assert.Equal(0, first.Bounds.Y);
            Assert.Equal(20, hidden.Bounds.Y);
            Assert.Equal(40, last.Bounds.Y);
        });
    }

    [Fact]
    public async Task DragCreatesRowsMovesBetweenThemAndRestoresLayout()
    {
        await AvaloniaTestSession.Run(() =>
        {
            var definition = new Toolbar();
            foreach (var name in new[] { "one", "two", "three" })
                definition.Add(name, new ToolbarItem { CreateControl = () => new Border { Width = 40, Height = 24 } });
            var panel = new ToolbarPanel();
            IReadOnlyList<string> reportedOrder = null;
            ViewHelper.InitToolbar(panel, definition, null, onOrderChanged: value => reportedOrder = value);
            IReadOnlyList<string> order = null;
            IReadOnlyDictionary<string, int> rows = null;
            panel.LayoutChanged = (newOrder, newRows) => { order = newOrder; rows = newRows; };

            var dock = new DockPanel();
            DockPanel.SetDock(panel, Avalonia.Controls.Dock.Top);
            dock.Children.Add(panel);
            dock.Children.Add(new Border());
            var window = new Window { Width = 500, Height = 300, Content = dock };
            window.Show();
            window.UpdateLayout();

            var second = panel.Children[1];
            var grip = (Control)((StackPanel)((Border)second).Child).Children[0];
            var start = grip.TranslatePoint(new Point(grip.Bounds.Width / 2, grip.Bounds.Height / 2), window).Value;
            var below = panel.TranslatePoint(new Point(10, panel.Bounds.Height + 15), window).Value;
            window.MouseDown(start, MouseButton.Left, RawInputModifiers.None);
            window.MouseMove(below, RawInputModifiers.LeftMouseButton);
            Assert.Contains(panel.Children.OfType<Border>(), group => group.BorderBrush == Brushes.DodgerBlue);
            window.MouseUp(below, MouseButton.Left, RawInputModifiers.None);
            window.UpdateLayout();

            Assert.DoesNotContain(panel.Children.OfType<Border>(), group => group.BorderBrush == Brushes.DodgerBlue);
            Assert.Equal(["one", "three", "two"], order);
            Assert.Equal(order, reportedOrder);
            Assert.Equal(1, rows["two"]);
            Assert.True(second.Bounds.Y > panel.Children[0].Bounds.Y);

            var restored = new ToolbarPanel();
            ViewHelper.InitToolbar(restored, definition, null, order);
            restored.SetRows(rows);
            Layout(restored, 500);
            Assert.True(restored.Children[2].Bounds.Y > restored.Children[0].Bounds.Y);

            restored.MoveGroup(restored.Children[2], new Point(0, 5));
            Layout(restored, 500);
            Assert.All(restored.Children, child => Assert.Equal(restored.Children[0].Bounds.Y, child.Bounds.Y));
            window.Close();
        });
    }

    [Fact]
    public async Task ReorderingAcrossRowsPreservesHiddenGroupsAndNormalizesRows()
    {
        await AvaloniaTestSession.Run(() =>
        {
            var panel = new ToolbarPanel();
            var first = new Border { Tag = "first", Width = 60, Height = 20 };
            var hidden = new Border { Tag = "hidden", Width = 60, Height = 20, IsVisible = false };
            var last = new Border { Tag = "last", Width = 60, Height = 20 };
            panel.Children.Add(first);
            panel.Children.Add(hidden);
            panel.Children.Add(last);
            panel.SetRows(new Dictionary<string, int> { ["first"] = 0, ["hidden"] = 1, ["last"] = 1 });
            IReadOnlyList<string> order = null;
            IReadOnlyDictionary<string, int> rows = null;
            panel.LayoutChanged = (newOrder, newRows) => { order = newOrder; rows = newRows; };
            Layout(panel, 300);

            panel.MoveGroup(first, new Point(200, last.Bounds.Center.Y));
            Layout(panel, 300);
            Assert.Equal(["hidden", "last", "first"], order);
            Assert.All(rows.Values, row => Assert.Equal(0, row));

            panel.MoveGroup(first, new Point(0, -5));
            Layout(panel, 300);
            Assert.Equal(["first", "hidden", "last"], order);
            Assert.Equal(0, rows["first"]);
            Assert.Equal(1, rows["hidden"]);
            hidden.IsVisible = true;
            Layout(panel, 300);
            Assert.True(hidden.Bounds.Y > first.Bounds.Y);
        });
    }

    private static void Layout(ToolbarPanel panel, double width)
    {
        panel.Measure(new Size(width, double.PositiveInfinity));
        panel.Arrange(new Rect(0, 0, width, panel.DesiredSize.Height));
    }
}
