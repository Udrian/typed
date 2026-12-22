using System.Text.Json;
using System.ComponentModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Data;
using Avalonia.Data.Converters;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using TypeD.ViewModel;

namespace TypeD.Models.Data.PropertyDefinitions;

/// <summary>Edits a string list with one item per line.</summary>
public sealed class StringListPropertyNode : PropertyNode
{
    private string _editingText;
    /// <summary>Creates a string-list property editor node.</summary>
    public StringListPropertyNode(Component component, Property property, Action<PropertyNode, object> valueChanged)
        : base(component, property, valueChanged) { }

    /// <summary>Gets or sets the items as separate lines; empty lines are omitted.</summary>
    public string Text
    {
        get => _editingText ?? (Value is List<string> values ? string.Join(Environment.NewLine, values) : "");
        set
        {
            _editingText = value ?? "";
            try
            {
                var values = _editingText.Split(new[] { "\r\n", "\n" }, StringSplitOptions.RemoveEmptyEntries).ToList();
                if (Value is not List<string> current || !current.SequenceEqual(values)) Value = values;
            }
            finally { _editingText = null; }
        }
    }

    /// <inheritdoc/>
    public override void RefreshValue()
    {
        base.RefreshValue();
        OnPropertyChanged(nameof(Text));
    }
}

/// <summary>Provides the shared string-list editor and C# representation.</summary>
public sealed class StringListPropertyDefinition : PropertyDefinition<List<string>, StringListPropertyNode>
{
    /// <inheritdoc/>
    protected override string TemplateUri => "";
    /// <inheritdoc/>
    protected override string TemplateKey => "";
    /// <inheritdoc/>
    public override string ToCode(List<string> value) =>
        "new global::System.Collections.Generic.List<string> { " +
        string.Join(", ", value.Select(item => JsonSerializer.Serialize(item))) + " }";

    /// <inheritdoc/>
    public override IDataTemplate CreateTemplate() => new FuncDataTemplate<StringListPropertyNode>((node, _) =>
    {
        if (node.Property.DynamicOptions != null) return CreatePicker(node);
        var editor = new TextBox { AcceptsReturn = true, MinHeight = 58, Classes = { "PropertyInput" } };
        editor.Bind(TextBox.TextProperty, new Binding(nameof(StringListPropertyNode.Text)) { Mode = BindingMode.TwoWay });
        editor.Bind(TextBox.IsReadOnlyProperty, new Binding(nameof(PropertyNode.ReadOnly)));
        return editor;
    });

    private static Control CreatePicker(StringListPropertyNode node)
    {
        // Avalonia passes null while recycling suggestion containers.
        string Label(string value) => value == null ? "" : node.Property.DynamicOptionLabel?.Invoke(node.Component, value) ?? value;
        var picker = new AutoCompleteBox
        {
            Name = "StringListPicker", Watermark = "Select an item...",
            MinimumPrefixLength = 0, FilterMode = AutoCompleteFilterMode.ContainsOrdinal, IsTextCompletionEnabled = true,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            ValueMemberBinding = new Binding(".") { Converter = new FuncValueConverter<string, string>(Label) },
            ItemTemplate = new FuncDataTemplate<string>((value, _) => new TextBlock { Text = Label(value) })
        };
        var choices = new Button
        {
            Name = "ShowStringListChoices", Padding = new Thickness(6),
            Content = new PathIcon { Width = 10, Height = 6, Data = Geometry.Parse("M0,0 L10,0 L5,6 Z") }
        };
        ToolTip.SetTip(choices, "Show available items");
        var add = new Button { Name = "AddStringListItem", Content = "+", Padding = new Thickness(8, 2) };
        ToolTip.SetTip(add, "Add selected item");
        var input = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto,Auto"), ColumnSpacing = 4 };
        input.Children.Add(picker);
        Grid.SetColumn(choices, 1);
        input.Children.Add(choices);
        Grid.SetColumn(add, 2);
        input.Children.Add(add);
        var selected = new StackPanel { Name = "SelectedStringListItems", Spacing = 3 };
        var panel = new StackPanel { Spacing = 4, Children = { input, selected } };
        List<string> Values() => node.Value as List<string> ?? new List<string>();
        List<string> Options() => node.Property.DynamicOptions(node.Component)
            .Where(item => !string.IsNullOrWhiteSpace(item)).Distinct(StringComparer.Ordinal)
            .Except(Values(), StringComparer.Ordinal).ToList();
        string Candidate() => Options().FirstOrDefault(item => Label(item) == picker.Text)
            ?? Options().FirstOrDefault(item => string.Equals(Label(item), picker.Text, StringComparison.OrdinalIgnoreCase));
        void UpdateAdd() => add.IsEnabled = !node.ReadOnly && Candidate() != null;
        void Refresh()
        {
            picker.ItemsSource = Options();
            selected.Children.Clear();
            foreach (var (value, index) in Values().Select((value, index) => (value, index)))
            {
                var remove = new Button
                {
                    Name = "RemoveStringListItem", Tag = value, Content = "X", Padding = new Thickness(6, 0),
                    IsEnabled = !node.ReadOnly
                };
                ToolTip.SetTip(remove, "Remove " + Label(value));
                remove.Click += (_, _) =>
                {
                    var values = Values().ToList();
                    values.RemoveAt(index);
                    node.Value = values;
                };
                var row = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), ColumnSpacing = 4 };
                row.Children.Add(new TextBlock
                {
                    Text = Label(value), VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap
                });
                Grid.SetColumn(remove, 1);
                row.Children.Add(remove);
                selected.Children.Add(row);
            }
            picker.IsEnabled = choices.IsEnabled = !node.ReadOnly;
            UpdateAdd();
        }
        void Add()
        {
            var value = Candidate() ?? throw new InvalidOperationException("Select an available item before adding it.");
            node.Value = Values().Append(value).ToList();
            picker.SelectedItem = null;
            picker.Text = "";
            picker.IsDropDownOpen = false;
        }
        add.Click += (_, _) => Add();
        picker.TextChanged += (_, _) => UpdateAdd();
        picker.AddHandler(InputElement.KeyDownEvent, (_, args) =>
        {
            if (args.Key != Key.Enter || !add.IsEnabled) return;
            Add();
            args.Handled = true;
        }, Avalonia.Interactivity.RoutingStrategies.Bubble, handledEventsToo: true);
        choices.Click += (_, _) =>
        {
            picker.Focus();
            picker.IsDropDownOpen = !picker.IsDropDownOpen;
        };
        void Changed(object sender, PropertyChangedEventArgs args)
        {
            if (args.PropertyName == nameof(PropertyNode.Value)) Refresh();
        }
        panel.AttachedToVisualTree += (_, _) => { node.PropertyChanged += Changed; Refresh(); };
        panel.DetachedFromVisualTree += (_, _) => node.PropertyChanged -= Changed;
        Refresh();
        return panel;
    }
}
