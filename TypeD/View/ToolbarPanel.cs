using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;

namespace TypeD.View
{
    /// <summary>A toolbar layout with draggable groups and persistent, manually arranged rows.</summary>
    public class ToolbarPanel : Avalonia.Controls.Panel
    {
        private readonly Dictionary<Control, int> _rows = new();
        private Border _previewGroup;
        private IBrush _previewBrush;

        /// <summary>Called after a group is dropped in a new position.</summary>
        public Action<IReadOnlyList<string>, IReadOnlyDictionary<string, int>> LayoutChanged { get; set; }

        /// <summary>Handles dragging a group between toolbar hosts.</summary>
        public Func<Control, PointerEventArgs, bool> GroupDragMoved { get; set; }
        /// <summary>Handles dropping a group between toolbar hosts.</summary>
        public Func<Control, PointerEventArgs, bool> GroupDragFinished { get; set; }
        /// <summary>Clears any external drag preview.</summary>
        public Action GroupDragCanceled { get; set; }

        /// <summary>Restores the row of each group; unlisted groups start in the first row.</summary>
        public void SetRows(IReadOnlyDictionary<string, int> rows)
        {
            _rows.Clear();
            foreach (var child in Children)
                _rows[child] = child.Tag is string name && rows.TryGetValue(name, out var row) ? Math.Max(0, row) : 0;
            InvalidateMeasure();
        }

        private int Row(Control child) => _rows.TryGetValue(child, out var row) ? row : 0;

        /// <summary>Highlights the target group for a drag, or clears it when the point is null.</summary>
        public void ShowDropPreview(Point? point)
        {
            if (_previewGroup != null)
                _previewGroup.BorderBrush = _previewBrush;
            _previewGroup = null;
            var visible = Children.Where(child => child.IsVisible).ToList();
            if (point.HasValue && visible.Count > 0)
            {
                var position = point.Value;
                var line = FindLine(visible, position);
                var target = line.FirstOrDefault(child => position.X < child.Bounds.Center.X) ?? line.Last();
                _previewGroup = target as Border;
                if (_previewGroup == null)
                    return;
                _previewBrush = _previewGroup.BorderBrush;
                _previewGroup.BorderBrush = Brushes.DodgerBlue;
            }
        }

        private static List<Control> FindLine(List<Control> visible, Point point)
        {
            var closest = visible.OrderBy(child => Math.Abs(point.Y - child.Bounds.Center.Y)).First();
            return visible.Where(child => child.Bounds.Y == closest.Bounds.Y)
                .OrderBy(child => child.Bounds.X).ToList();
        }

        /// <summary>Moves a group to the row and position indicated by a point relative to this panel.</summary>
        public void MoveGroup(Control group, Point point)
        {
            if (!Children.Contains(group))
                throw new ArgumentException("The group does not belong to this toolbar.", nameof(group));

            var visible = Children.Where(child => child.IsVisible).ToList();
            if (visible.Count == 0)
                return;

            var oldIndex = Children.IndexOf(group);
            int row;
            int insert;
            if (point.Y < 0)
            {
                foreach (var child in Children)
                    _rows[child] = Row(child) + 1;
                row = 0;
                insert = 0;
            }
            else if (point.Y >= Bounds.Height)
            {
                row = Children.Max(Row) + 1;
                insert = Children.Count;
            }
            else
            {
                var lineChildren = FindLine(visible, point);
                var target = lineChildren.FirstOrDefault(child => point.X < child.Bounds.Center.X);
                row = Row(lineChildren[0]);
                insert = target != null
                    ? Children.IndexOf(target)
                    : Children.IndexOf(lineChildren.Last()) + 1;
            }

            _rows[group] = row;
            if (insert > oldIndex)
                insert--;
            if (insert != oldIndex)
            {
                Children.RemoveAt(oldIndex);
                Children.Insert(insert, group);
            }

            var rowOrder = Children.Select(Row).Distinct().OrderBy(value => value).ToList();
            foreach (var child in Children)
                _rows[child] = rowOrder.IndexOf(Row(child));
            InvalidateMeasure();
            LayoutChanged?.Invoke(Children.Select(child => (string)child.Tag).ToList(),
                Children.ToDictionary(child => (string)child.Tag, Row));
        }

        /// <inheritdoc/>
        protected override Size MeasureOverride(Size availableSize)
        {
            foreach (var child in Children)
                child.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            return ArrangeGroups(availableSize.Width, false);
        }

        /// <inheritdoc/>
        protected override Size ArrangeOverride(Size finalSize)
        {
            ArrangeGroups(finalSize.Width, true);
            return finalSize;
        }

        private Size ArrangeGroups(double width, bool arrange)
        {
            var x = 0.0;
            var y = 0.0;
            var lineHeight = 0.0;
            var maxWidth = 0.0;
            int? row = null;
            var line = new List<Control>();

            void FinishLine()
            {
                if (line.Count == 0)
                    return;
                if (arrange)
                {
                    var left = 0.0;
                    foreach (var child in line)
                    {
                        child.Arrange(new Rect(left, y, child.DesiredSize.Width, lineHeight));
                        left += child.DesiredSize.Width;
                    }
                }
                maxWidth = Math.Max(maxWidth, x);
                y += lineHeight;
                x = 0;
                lineHeight = 0;
                line.Clear();
            }

            foreach (var child in Children.Where(child => child.IsVisible).OrderBy(Row))
            {
                var childRow = Row(child);
                if (line.Count > 0 && (childRow != row || x + child.DesiredSize.Width > width))
                    FinishLine();
                row = childRow;
                line.Add(child);
                x += child.DesiredSize.Width;
                lineHeight = Math.Max(lineHeight, child.DesiredSize.Height);
            }
            FinishLine();
            return new Size(maxWidth, y);
        }
    }
}
