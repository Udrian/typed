using TypeD.View;
using TypeD.ViewModel;

namespace TypeD.Helpers
{
    /// <summary>
    /// Helpers that build Avalonia UI from the editor's view definitions.
    /// </summary>
    public static class ViewHelper
    {
        /// <summary>Builds a context menu, placing last entries after all other contributions.</summary>
        public static void InitContextMenu(Avalonia.Controls.ContextMenu contextMenu, Menu menu, ViewModelBase model)
        {
            var items = menu.Items.Where(item => !item.IsLast).ToList();
            var lastItems = menu.Items.Where(item => item.IsLast && !item.IsSeparator).ToList();
            if (lastItems.Count > 0)
            {
                items.Add(new MenuItem { IsSeparator = true });
                items.AddRange(lastItems);
            }

            var separatorPending = false;
            foreach (var item in items)
            {
                if (item.IsSeparator)
                {
                    separatorPending = contextMenu.Items.Count > 0;
                    continue;
                }

                if (separatorPending)
                    contextMenu.Items.Add(new Avalonia.Controls.Separator());
                separatorPending = false;
                InitMenu(contextMenu, item, model);
            }
        }

        /// <summary>Adds a menu item and its sub items to an Avalonia menu, reusing items that already exist.</summary>
        /// <param name="currentMenu">The menu or menu item to add to.</param>
        /// <param name="item">The menu item definition.</param>
        /// <param name="model">The view model that supplies click parameters.</param>
        public static void InitMenu(Avalonia.Controls.ItemsControl currentMenu, MenuItem item, ViewModelBase model)
        {
            if (item.IsSeparator)
            {
                currentMenu.Items.Add(new Avalonia.Controls.Separator());
                return;
            }
            Avalonia.Controls.MenuItem newMenuItem = null;
            foreach (var i in currentMenu.Items)
            {
                if (i is Avalonia.Controls.MenuItem mi && mi.Header is string header && header == item.Name)
                {
                    newMenuItem = mi;
                    break;
                }
            }

            if (newMenuItem == null)
            {
                newMenuItem = new Avalonia.Controls.MenuItem() { Header = item.Name };
                if (item.Click != null)
                {
                    newMenuItem.Click += (object sender, Avalonia.Interactivity.RoutedEventArgs e) =>
                    {
                        object param = null;
                        if (!string.IsNullOrEmpty(item.ClickParameter))
                        {
                            var type = model.GetType();
                            param = type.GetProperties().FirstOrDefault(p => p.Name == item.ClickParameter)?.GetValue(model);
                        }
                        item.Click(param);
                    };
                }
                currentMenu.Items.Add(newMenuItem);
            }
            newMenuItem.IsEnabled = item.IsEnabled;
            currentMenu = newMenuItem;

            foreach (var menu in item.Items)
            {
                InitMenu(currentMenu, menu, model);
            }
        }

        /// <summary>
        /// Builds the toolbar groups into the panel. Groups get a grip that can be dragged to reorder them;
        /// onOrderChanged is called with the group names in their new order.
        /// </summary>
        public static void InitToolbar(Avalonia.Controls.Panel panel, Toolbar toolbar, ViewModelBase model, IEnumerable<string> groupOrder = null, Action<IReadOnlyList<string>> onOrderChanged = null)
        {
            panel.Children.Clear();

            var order = groupOrder?.ToList() ?? new List<string>();
            var groups = toolbar.Groups
                .Where(g => g.Items.Count > 0)
                .Select((g, index) => new { Group = g, Index = index })
                .OrderBy(g => { var i = order.IndexOf(g.Group.Name); return i < 0 ? int.MaxValue : i; })
                .ThenBy(g => g.Index)
                .Select(g => g.Group);

            foreach (var group in groups)
            {
                panel.Children.Add(CreateToolbarGroup(panel, group, model, onOrderChanged));
            }
        }

        private static Avalonia.Controls.Control CreateToolbarGroup(Avalonia.Controls.Panel panel, ToolbarGroup group, ViewModelBase model, Action<IReadOnlyList<string>> onOrderChanged)
        {
            var buttons = new List<(Avalonia.Controls.Primitives.ToggleButton Button, ToolbarItem Item)>();
            var items = new Avalonia.Controls.StackPanel() { Orientation = Avalonia.Layout.Orientation.Horizontal, Spacing = 2 };
            foreach (var item in group.Items)
            {
                var control = item.CreateControl?.Invoke();
                items.Children.Add(control ?? CreateToolbarButton(item, group, model, buttons));
            }

            var grip = new Avalonia.Controls.Border()
            {
                Width = 10,
                Background = Avalonia.Media.Brushes.Transparent,
                Cursor = new Avalonia.Input.Cursor(Avalonia.Input.StandardCursorType.SizeAll),
                Child = new Avalonia.Controls.TextBlock()
                {
                    Text = "⋮",
                    FontWeight = Avalonia.Media.FontWeight.Bold,
                    Opacity = 0.6,
                    HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Center,
                    VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center
                }
            };
            Avalonia.Controls.ToolTip.SetTip(grip, panel is ToolbarPanel toolbarPanel
                ? toolbarPanel.GroupDragFinished != null
                    ? $"Drag the {group.Name} toolbar to rearrange it or attach it to a panel"
                    : $"Drag the {group.Name} toolbar; drop above or below the toolbar to create a row"
                : $"Drag to move the {group.Name} toolbar");

            var container = new Avalonia.Controls.Border()
            {
                Tag = group.Name,
                Margin = new Avalonia.Thickness(2, 2, 6, 2),
                Padding = new Avalonia.Thickness(0, 0, 4, 0),
                CornerRadius = new Avalonia.CornerRadius(3),
                BorderThickness = new Avalonia.Thickness(1),
                BorderBrush = Avalonia.Media.Brushes.Gray,
                Child = new Avalonia.Controls.StackPanel()
                {
                    Orientation = Avalonia.Layout.Orientation.Horizontal,
                    Children = { grip, items }
                }
            };

            AttachToolbarDrag(panel, grip, container, onOrderChanged);
            return container;
        }

        private static Avalonia.Controls.Control CreateToolbarButton(ToolbarItem item, ToolbarGroup group, ViewModelBase model, List<(Avalonia.Controls.Primitives.ToggleButton Button, ToolbarItem Item)> toggles)
        {
            Avalonia.Controls.Button button;
            if (item.IsToggle)
            {
                var toggle = new Avalonia.Controls.Primitives.ToggleButton() { IsChecked = item.IsChecked?.Invoke() ?? false };
                toggles.Add((toggle, item));
                button = toggle;
            }
            else
            {
                button = new Avalonia.Controls.Button();
            }

            button.Padding = new Avalonia.Thickness(5);
            button.IsEnabled = item.IsEnabled?.Invoke() ?? true;
            Avalonia.Controls.ToolTip.SetTip(button, item.ToolTip ?? item.Name);

            var icon = CreateToolbarIcon(item);
            if (icon != null)
            {
                button.Content = icon;
            }
            else
            {
                button.Content = item.Name;
            }

            button.Click += (sender, e) =>
            {
                try
                {
                    if (item.Click == null)
                        return;

                    object param = null;
                    if (!string.IsNullOrEmpty(item.ClickParameter))
                    {
                        param = model.GetType().GetProperties().FirstOrDefault(p => p.Name == item.ClickParameter)?.GetValue(model);
                    }
                    item.Click(param);
                }
                finally
                {
                    // Each toggle reflects its own state, so mutually exclusive toggles (tools) update each other
                    // while independent toggles (view options) do not
                    if (item.IsToggle)
                    {
                        foreach (var (other, otherItem) in toggles)
                        {
                            if (otherItem.IsChecked != null)
                                other.IsChecked = otherItem.IsChecked();
                        }
                    }
                }
            };

            return button;
        }

        private static Avalonia.Controls.Control CreateToolbarIcon(ToolbarItem item)
        {
            if (!string.IsNullOrEmpty(item.IconPath))
            {
                try
                {
                    using var stream = Avalonia.Platform.AssetLoader.Open(new Uri(item.IconPath));
                    return new Avalonia.Controls.Image()
                    {
                        Source = new Avalonia.Media.Imaging.Bitmap(stream),
                        Width = 16,
                        Height = 16
                    };
                }
                catch (Exception exception)
                {
                    System.Diagnostics.Trace.TraceError($"Could not load toolbar icon {item.IconPath}: {exception}");
                }
            }

            if (!string.IsNullOrEmpty(item.IconData))
            {
                return new Avalonia.Controls.PathIcon()
                {
                    Data = Avalonia.Media.Geometry.Parse(item.IconData),
                    Width = 16,
                    Height = 16
                };
            }

            return null;
        }

        private static void AttachToolbarDrag(Avalonia.Controls.Panel panel, Avalonia.Controls.Control grip, Avalonia.Controls.Control container, Action<IReadOnlyList<string>> onOrderChanged)
        {
            var dragging = false;

            grip.PointerPressed += (sender, e) =>
            {
                if (!e.GetCurrentPoint(grip).Properties.IsLeftButtonPressed)
                    return;
                dragging = true;
                container.Opacity = 0.6;
                e.Pointer.Capture(grip);
                e.Handled = true;
            };

            grip.PointerMoved += (sender, e) =>
            {
                if (!dragging)
                    return;

                if (container.Parent is ToolbarPanel toolbarPanel)
                {
                    if (toolbarPanel.GroupDragMoved?.Invoke(container, e) != true)
                        toolbarPanel.ShowDropPreview(e.GetPosition(toolbarPanel));
                    e.Handled = true;
                    return;
                }

                var x = e.GetPosition(panel).X;
                var index = panel.Children.IndexOf(container);
                var target = index;
                for (var i = 0; i < panel.Children.Count; i++)
                {
                    var bounds = panel.Children[i].Bounds;
                    if (x >= bounds.Left && x < bounds.Right)
                    {
                        target = i;
                        break;
                    }
                }

                if (target != index)
                {
                    panel.Children.RemoveAt(index);
                    panel.Children.Insert(target, container);
                }
                e.Handled = true;
            };

            void EndDrag(Avalonia.Input.PointerEventArgs e)
            {
                if (!dragging)
                    return;
                dragging = false;
                container.Opacity = 1;
                var toolbarPanel = container.Parent as ToolbarPanel;
                var position = e.GetPosition(toolbarPanel ?? panel);
                e.Pointer.Capture(null);
                if (toolbarPanel != null)
                {
                    toolbarPanel.ShowDropPreview(null);
                    if (toolbarPanel.GroupDragFinished?.Invoke(container, e) != true)
                        toolbarPanel.MoveGroup(container, position);
                    onOrderChanged?.Invoke(toolbarPanel.Children.Select(c => (string)c.Tag).ToList());
                }
                else
                    onOrderChanged?.Invoke(panel.Children.Select(c => (string)c.Tag).ToList());
            }

            grip.PointerReleased += (sender, e) => EndDrag(e);
            grip.PointerCaptureLost += (sender, e) =>
            {
                if (dragging)
                {
                    dragging = false;
                    container.Opacity = 1;
                    if (container.Parent is ToolbarPanel toolbarPanel)
                    {
                        toolbarPanel.ShowDropPreview(null);
                        toolbarPanel.GroupDragCanceled?.Invoke();
                    }
                    else
                        onOrderChanged?.Invoke(panel.Children.Select(c => (string)c.Tag).ToList());
                }
            };
        }
    }
}
