using TypeD.Code;
using TypeD.Components;
using TypeD.Helpers;
using TypeD.Models;
using TypeD.Models.Data;
using TypeD.Models.Interfaces;

namespace TypeDTest;
public class ComponentChangeTests
{
    [Fact]
    public void AssigningIdBeforePropertyExtractionCreatesPersistentIdentifierMetadata()
    {
        var component = new Component();
        component.ID = "instance-id";
        var property = Assert.Single(component.Properties);
        Assert.Equal("instance-id", component.ID);
        Assert.Equal("ID", property.Name);
        Assert.Equal(typeof(string), property.Type);
        Assert.True(property.ReadOnly);
        component.ID = "updated-id";
        Assert.Same(property, Assert.Single(component.Properties));
        Assert.Equal("updated-id", component.ID);
    }

    [Fact]
    public void HasChanges_ReturnsFalseForUnmodifiedDefinitionChild()
    {
        var parent = new Component();
        var child = CreateComponent("default");
        parent.Children.Add(child);
        parent.DefinitionChildren.Add(child);

        Assert.False(parent.HasChanges);
    }

    [Fact]
    public void HasChanges_ReturnsTrueForChangedDefinitionGrandchild()
    {
        var parent = new Component();
        var child = new Component();
        var grandchild = CreateComponent("changed");
        grandchild.OveriddenProperties[0].Value = "default";
        parent.Children.Add(child);
        parent.DefinitionChildren.Add(child);
        child.Children.Add(grandchild);
        child.DefinitionChildren.Add(grandchild);

        Assert.True(parent.HasChanges);
    }

    [Fact]
    public void HasChanges_ReturnsTrueForAddedChild()
    {
        var parent = new Component();
        parent.Children.Add(CreateComponent("default"));

        Assert.True(parent.HasChanges);
    }

    [Fact]
    public void HasChanges_ReturnsFalseWhenPropertyMatchesItsDefinition()
    {
        var component = CreateComponent("default");
        component.OveriddenProperties[0].Value = "default";

        Assert.False(component.HasPropertyOverrides);
        Assert.False(component.HasChanges);
    }

    [Fact]
    public void HasChanges_ReturnsTrueWhenPropertyHasNoDefinitionValue()
    {
        var component = new Component();
        component.Properties.Add(new Property { Name = "AddedProperty", Value = "value" });

        Assert.True(component.HasPropertyOverridesFor("AddedProperty"));
        Assert.True(component.HasChanges);
    }

    [Fact]
    public void HasChanges_ReturnsTrueWhenInheritedChildWasRemoved()
    {
        var component = new Component();
        var child = CreateComponent("default");
        child.Removed = true;
        component.Children.Add(child);
        component.DefinitionChildren.Add(child);

        Assert.True(component.HasChanges);
    }

    [Fact]
    public void ChildOrderChanged_DetectsOnlyNonDefaultOrdering()
    {
        var first = new Component();
        var second = new Component();
        var added = new Component();
        var component = new Component();
        component.DefinitionChildren.AddRange([first, second]);
        component.Children.AddRange([first, second, added]);

        Assert.False(component.ChildOrderChanged);

        component.Children.Reverse();

        Assert.True(component.ChildOrderChanged);
    }

    [Fact]
    public void ComponentProperties_ResolveNamesInheritanceAndIcons()
    {
        var baseComponent = new Component
        {
            ClassName = nameof(Component),
            Namespace = typeof(Component).Namespace,
            Icon = "base.png"
        };
        var component = new Component
        {
            ClassName = "Child",
            Namespace = "Example",
            BaseInheritedComponent = baseComponent
        };

        Assert.Equal("Example.Child", component.FullName);
        Assert.Equal("Child", component.Name);
        Assert.Equal("base.png", component.ResolvedIcon);
        Assert.Same(baseComponent, component.RootBaseComponent);
        Assert.True(component.IsBasedOn(typeof(Component)));
        Assert.False(component.IsBasedOn(null));

        component.Properties.Add(new Property { Name = "Name", Value = "Friendly name" });
        component.Properties.Add(new Property { Name = "ID", Value = "component-id" });

        Assert.Equal("Friendly name", component.Name);
        component.Name = "Renamed";
        component.ID = "updated-id";
        Assert.Equal("Renamed", component.Properties[0].Value);
        Assert.Equal("updated-id", component.ID);
    }

    [Fact]
    public void ChildInstanceLimit_CountsActiveInstancesOfEachTypeIncludingInheritedChildren()
    {
        var inherited = new Component();
        var parent = Parent(inherited);
        var child = LimitedChild("Limited", 2);
        var other = LimitedChild("Other", 2);
        inherited.Children.Add(LimitedChild("Limited", 2));
        parent.Children.Add(other);

        Assert.True(parent.Template.CanAddChild(child));
        var existing = LimitedChild("Limited", 2);
        parent.Children.Add(existing);
        Assert.False(parent.Template.CanAddChild(child));
        Assert.True(parent.Template.CanAddChild(other));

        existing.Removed = true;
        Assert.True(parent.Template.CanAddChild(child));
        inherited.Children[0].Removed = true;
        Assert.True(parent.Template.CanAddChild(child));
    }

    [Fact]
    public void ChildInstanceLimit_SupportsUnlimitedZeroAndRejectsInvalidLimits()
    {
        var parent = Parent();
        var child = LimitedChild("Child", -1);
        parent.Children.Add(LimitedChild("Child", -1));
        Assert.True(parent.Template.CanAddChild(child));
        ((TestTemplate)child.Template).Limit = 0;
        Assert.False(parent.Template.CanAddChild(child));
        ((TestTemplate)child.Template).Limit = -2;
        Assert.Throws<InvalidOperationException>(() => parent.Template.CanAddChild(child));
    }

    [Fact]
    public void ChildInstanceLimit_RejectsMovesAndRestoresWhenParentIsFull()
    {
        var parent = Parent();
        var occupied = LimitedChild("Limited", 1);
        var removed = LimitedChild("Limited", 1);
        removed.Removed = true;
        typeof(Component).GetProperty(nameof(Component.ParentComponent)).SetValue(removed, parent);
        var source = Parent();
        var moving = LimitedChild("Limited", 1);
        typeof(Component).GetProperty(nameof(Component.ParentComponent)).SetValue(moving, source);
        source.Children.Add(moving);

        Assert.True(ComponentMoveRules.TryResolve(moving, parent, MovePosition.Child, out _, out _));
        parent.Children.AddRange([occupied, removed]);
        Assert.False(ComponentMoveRules.TryResolve(moving, parent, MovePosition.Child, out _, out _));
        var model = (IComponentModel)Activator.CreateInstance(typeof(Component).Assembly.GetType("TypeD.Models.ComponentModel", true));
        Assert.Throws<InvalidOperationException>(() => model.SetRemoved(null, removed, false));
        Assert.True(removed.Removed);
    }

    private static Component Parent(Component inherited = null)
    {
        var template = new TestTemplate();
        var parent = new Component { ClassName = "Parent", Namespace = "Example", BaseInheritedComponent = inherited, Template = template };
        typeof(ComponentTemplate).GetProperty(nameof(ComponentTemplate.Component)).SetValue(template, parent);
        return parent;
    }

    private static Component LimitedChild(string name, int limit) =>
        new Component { ClassName = name, Namespace = "Example", Template = new TestTemplate { Limit = limit } };

    private sealed class TestTemplate : ComponentTemplate<TestCode>
    {
        public int Limit { get; set; } = -1;
        public override int MaxInstancesPerParent => Limit;
        public override void ChildrenFilter(FilterHelper filter) => filter.Filters = "Example.Limited;";
    }

    private sealed class TestCode(Component component) : ComponentTypeCode(component)
    {
        public override Type TypeOBaseType => typeof(object);
        protected override void InitClass() { }
        protected override void InitTypeDClass() { }
    }

    private static Component CreateComponent(string value)
    {
        var component = new Component();
        component.Properties.Add(new Property
        {
            Name = "PropertyA",
            Value = value
        });
        component.OveriddenProperties.Add(new Property
        {
            Name = "PropertyA",
            Value = value
        });
        return component;
    }
}
