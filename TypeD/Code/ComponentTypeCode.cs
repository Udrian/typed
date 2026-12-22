using TypeD.Helpers;
using TypeD.Models.Data;
using TypeD.Models.Interfaces;
using TypeD.ViewModel;

namespace TypeD.Code
{
    /// <summary>
    /// Represents an abstract base class for defining and analyzing component type codes.
    /// </summary>
    /// <remarks>This class provides a framework for working with component type codes, including properties 
    /// to access the base type, determine if the component is a base type, and retrieve associated components. It is
    /// designed to be extended by derived classes that implement specific behavior for component type
    /// analysis.</remarks>
    public abstract class ComponentTypeCode : TypeDCodalyzer
    {
        // Properties
        /// <summary>
        /// Gets the base type of the current type.
        /// </summary>
        public abstract Type TypeOBaseType { get; }
        /// <summary>
        /// Gets a value indicating whether the current type is the base component type.
        /// </summary>
        public virtual bool IsBaseComponentType
        {
            get
            {
                return BaseClass == TypeOBaseType.FullName;
            }
        }

        /// <summary>
        /// Gets the component associated with the current instance.
        /// </summary>
        public Component Component { get; private set; }

        /// <summary>
        /// Gets the base inherited component of the current component.
        /// </summary>
        public Component BaseInheritedComponent { get { return Component.BaseInheritedComponent; } }

        // Constructors
        /// <summary>
        /// Initializes a new instance of the <see cref="ComponentTypeCode"/> class using the specified component.
        /// </summary>
        /// <param name="component">The <see cref="Component"/> instance used to initialize this object. Must not be <see langword="null"/>.</param>
        public ComponentTypeCode(Component component)
        {
            ClassName = component.ClassName;
            Namespace = component.Namespace;
            Component = component;
            BaseClass = BaseInheritedComponent == null ? TypeOBaseType.FullName : BaseInheritedComponent.FullName;
            TypeDFile.DynamicProperties = DynamicTypeDProperties;
        }

        private static readonly string[] ReservedNames =
        {
            "ID", "Name", "Pause", "Hidden", "DrawOrder", "Parent", "Entities", "Drawables", "Game", "Scene", "Context",
            "Initialize", "Update", "Draw", "Remove", "Destroy", "Position", "Size", "Origin", "Rotation", "Scale", "Logics",
            "FullParentPath", "Visible", "Enabled", "CreateData", "GetData", "DestroyData"
        };

        private const string DrawStackTypeName = "TypeOEngine.Typedeaf.Core.Engine.DrawStack";
        private const string EntityDataTypeName = "TypeOEngine.Typedeaf.Core.Entities.EntityData";
        private static TypeD.Components.ComponentTemplate InstanceTemplate(Component component) =>
            component.Template ?? component.RootBaseComponent.Template;

        private string GetStackPropertyCode(Component stack, string name, Type type, object fallback)
        {
            var property = stack.Properties.FirstOrDefault(p => p.Name == name);
            return GetValueCode(type, property?.Value ?? fallback);
        }

        private Dictionary<Component, string> GetChildNames()
        {
            var names = new Dictionary<Component, string>();
            var used = new HashSet<string>(ReservedNames) { Component.ClassName };
            for (var declaring = Component; declaring != null; declaring = declaring.BaseInheritedComponent)
            {
                foreach (var customProperty in declaring.CustomProperties)
                    used.Add(customProperty.Name);
            }
            CollectChildren(Component, false, names, used);
            return names;
        }

        private void CollectChildren(Component parent, bool instanceChildrenOnly, Dictionary<Component, string> names, HashSet<string> used)
        {
            foreach (var child in parent.Children)
            {
                var definitionChild = instanceChildrenOnly && parent.DefinitionChildren.Contains(child);
                if (definitionChild && (!child.HasChanges || child.Removed))
                    continue;

                var baseTypeName = child.RootBaseComponent.FullName;
                if (baseTypeName == DrawStackTypeName)
                {
                    if (!child.Removed)
                        CollectChildren(child, false, names, used);
                    continue;
                }
                var isEntity = baseTypeName == "TypeOEngine.Typedeaf.Core.Entities.Entity";
                var isDrawable = baseTypeName == "TypeOEngine.Typedeaf.Core.Entities.Drawables.Drawable";
                var isLogic = baseTypeName == "TypeOEngine.Typedeaf.Core.Logic";
                var isData = baseTypeName == EntityDataTypeName;
                var isCustom = InstanceTemplate(child)?.SupportsInstanceCreation == true;
                if (!isEntity && !isDrawable && !isLogic && !isData && !isCustom)
                    continue;

                if (!definitionChild && !child.Removed)
                {
                    var name = CSharpIdentifier.Sanitize(child.Name);
                    var candidate = name;
                    for (var i = 2; !used.Add(candidate); i++)
                        candidate = name + i;
                    names[child] = candidate;
                }

                if (isEntity || isLogic)
                    CollectChildren(child, true, names, used);
            }
        }

        private List<Codalyzer.Property> ChildProperties()
        {
            return GetChildNames().Select(pair => new Codalyzer.Property(
                $"{(pair.Key.Public ? "public" : "protected")} {pair.Key.FullName} {pair.Value}",
                writer =>
                {
                    if (IsDirectDataChild(pair.Key))
                        writer.AddLine($"get => GetData<{pair.Key.FullName}>();");
                    else
                    {
                        writer.AddLine("get;");
                        writer.AddLine("private set;");
                    }
                })).ToList();
        }

        private bool IsDirectDataChild(Component child)
        {
            return Component.RootBaseComponent.FullName == "TypeOEngine.Typedeaf.Core.Entities.Entity"
                && Component.Children.Contains(child) && child.RootBaseComponent.FullName == EntityDataTypeName;
        }

        private List<Codalyzer.Property> DynamicTypeDProperties()
        {
            var properties = ChildProperties();
            properties.AddRange(CustomPropertyCodes());
            var injections = Component.Children.Where(child => !child.Removed)
                .Select(child => InstanceTemplate(child)?.ParentInjectionType)
                .Where(type => !string.IsNullOrEmpty(type)).Distinct(StringComparer.Ordinal).ToList();
            for (var i = 0; i < injections.Count; i++)
                properties.Add(new Codalyzer.Property($"private global::{injections[i]} __typeDInjection{i}")
                {
                    Attributes = new List<string> { "[global::TypeOEngine.Typedeaf.Core.Attributes.TypeOInject]" }
                });
            return properties;
        }

        /// <summary>Creates the generated C# properties for the user defined properties of the component.</summary>
        private List<Codalyzer.Property> CustomPropertyCodes()
        {
            var properties = new List<Codalyzer.Property>();
            foreach (var customProperty in Component.CustomProperties)
            {
                if (string.IsNullOrEmpty(customProperty.Name))
                    continue;

                var type = ResolveType(customProperty.TypeName);
                var typeName = type != null ? GetTypeCodeName(type) : customProperty.TypeName;
                var access = customProperty.Access.ToString().ToLowerInvariant();
                var group = EscapeString(customProperty.Group ?? "General");
                var arguments = string.IsNullOrEmpty(customProperty.Description)
                    ? $"Group = \"{group}\""
                    : $"\"{EscapeString(customProperty.Description)}\", Group = \"{group}\"";
                properties.Add(new Codalyzer.Property($"{access} {typeName} {customProperty.Name}")
                {
                    Attributes = new List<string>
                    {
                        $"[TypeOEngine.Typedeaf.Core.Attributes.TypeOProperty({arguments})]"
                    },
                    Initializer = customProperty.DefaultValue == null || type == null
                        ? null
                        : GetValueCode(type, customProperty.DefaultValue)
                });
            }
            return properties;
        }

        private static string EscapeString(string value)
        {
            return value
                .Replace("\\", "\\\\")
                .Replace("\"", "\\\"")
                .Replace("\r", "\\r")
                .Replace("\n", "\\n")
                .Replace("\t", "\\t");
        }

        private static Type ResolveType(string typeName)
        {
            if (string.IsNullOrEmpty(typeName))
                return null;
            return Type.GetType(typeName) ?? AppDomain.CurrentDomain.GetAssemblies()
                .SelectMany(a => { try { return a.GetTypes(); } catch { return Type.EmptyTypes; } })
                .FirstOrDefault(t => t.FullName == typeName);
        }

        private static string GetTypeCodeName(Type type)
        {
            if (type == typeof(bool)) return "bool";
            if (type == typeof(int)) return "int";
            if (type == typeof(long)) return "long";
            if (type == typeof(float)) return "float";
            if (type == typeof(double)) return "double";
            if (type == typeof(string)) return "string";
            return type.FullName;
        }

        /// <summary>Writes the code that sets the component's properties and creates its children.</summary>
        protected virtual void TypeDInitializeCode()
        {
            if (Component.Properties.Count > 0)
                Writer.AddLine("//Properties");
            foreach (var property in Component.Properties)
            {
                AddPropertyCode(property);
            }
            
            if(Component.Properties.Count > 0)
                Writer.NewLine();
            if (Component.Children.Count > 0)
                Writer.AddLine("//Children");
            var childIndex = 0;
            var childNames = GetChildNames();
            AddChildrenCode(Component, "this", false, ref childIndex, childNames);
            if (Component.Children.Count > 0)
                Writer.NewLine();
        }

        private void AddChildrenCode(Component parent, string parentExpression, bool instanceChildrenOnly, ref int childIndex, Dictionary<Component, string> childNames, string drawStackVariable = null)
        {
            foreach (var childComponent in parent.Children.OrderBy(child => child.RootBaseComponent.FullName == EntityDataTypeName ? 0 : 1))
            {
                var definitionChild = instanceChildrenOnly && parent.DefinitionChildren.Contains(childComponent);
                if (definitionChild && !childComponent.HasChanges)
                    continue;

                if (childComponent.RootBaseComponent.FullName == DrawStackTypeName)
                {
                    if (childComponent.Removed)
                        continue;

                    var stackVariable = $"child{childIndex++}";
                    Writer.AddLeftCurlyBracket();
                    Writer.AddLine($"var {stackVariable} = {parentExpression}.CreateDrawStack(\"{childComponent.ID}\", {GetStackPropertyCode(childComponent, "Name", typeof(string), childComponent.Name)}, {GetStackPropertyCode(childComponent, "DrawOrder", typeof(int), 0)}, {GetStackPropertyCode(childComponent, "IgnoreCamera", typeof(bool), false)});");
                    AddChildrenCode(childComponent, parentExpression, false, ref childIndex, childNames, stackVariable);
                    Writer.AddRightCurlyBrackets();
                    continue;
                }

                var isEntity = childComponent.RootBaseComponent.FullName == "TypeOEngine.Typedeaf.Core.Entities.Entity";
                var isDrawable = childComponent.RootBaseComponent.FullName == "TypeOEngine.Typedeaf.Core.Entities.Drawables.Drawable";
                var isLogic = childComponent.RootBaseComponent.FullName == "TypeOEngine.Typedeaf.Core.Logic";
                var template = InstanceTemplate(childComponent);
                var isCustom = template?.SupportsInstanceCreation == true;
                if ((isLogic || isCustom) && childComponent.Removed && !definitionChild)
                    continue;
                var isData = childComponent.RootBaseComponent.FullName == EntityDataTypeName;
                if (!isEntity && !isDrawable && !isLogic && !isData && !isCustom)
                {
                    continue;
                }

                var localName = $"child{childIndex++}";
                var directDataChild = isData && IsDirectDataChild(childComponent);
                var useProperty = childNames.TryGetValue(childComponent, out var childName);
                var childExpression = useProperty ? $"this.{childName}" : localName;
                if (isData)
                {
                    if (!definitionChild && childComponent.Removed)
                        continue;
                    Writer.AddLeftCurlyBracket();
                    var id = EscapeString(childComponent.ID);
                    if (definitionChild)
                    {
                        Writer.AddLine($"var {childExpression} = {parentExpression}.GetData<{childComponent.FullName}>();");
                        if (childComponent.Removed)
                        {
                            Writer.AddLine($"if ({childExpression} != null) {parentExpression}.DestroyData({childExpression});");
                            Writer.AddRightCurlyBrackets();
                            continue;
                        }
                    }
                    else
                    {
                        var create = $"{parentExpression}.CreateData<{childComponent.FullName}>(\"{id}\")";
                        if (directDataChild && useProperty)
                            Writer.AddLine($"{create};");
                        else
                            Writer.AddLine($"{(useProperty ? "" : "var ")}{childExpression} = {create};");
                    }
                    foreach (var property in childComponent.Properties)
                    {
                        if (childComponent.HasPropertyOverridesFor(property.Name))
                            AddPropertyCode(property, $"{childExpression}.");
                    }
                    Writer.AddRightCurlyBrackets();
                    continue;
                }

                var collection = isEntity ? $"{parentExpression}.Entities"
                    : isLogic ? $"{parentExpression}.Logics" : $"{parentExpression}.Drawables";
                if (drawStackVariable != null && isDrawable)
                    collection = $"{drawStackVariable}.DrawableManager";
                Writer.AddLeftCurlyBracket();
                if (definitionChild)
                {
                    var accessor = isEntity ? "GetEntityByID" : isLogic ? "GetLogicByID" : "GetDrawableByID";
                    var path = $"(({parentExpression} as TypeOEngine.Typedeaf.Core.Engine.Interfaces.IHasParent)?.FullParentPath ?? \"\") + {parentExpression}.ID + \"/{EscapeString(childComponent.ID)}\"";
                    var lookup = isCustom
                        ? template.GetInstanceLookupCode(childComponent, parentExpression, path)
                            ?? throw new InvalidOperationException($"Component '{childComponent.FullName}' has no inherited-instance lookup code.")
                        : $"{collection}.{accessor}<{childComponent.FullName}>({path})";
                    Writer.AddLine($"var {childExpression} = {lookup};");
                    if (childComponent.Removed)
                    {
                        var remove = isEntity ? $"{childExpression}?.Remove();"
                            : isCustom ? template.GetInstanceRemovalCode(childComponent, parentExpression, childExpression)
                                ?? throw new InvalidOperationException($"Component '{childComponent.FullName}' has no instance removal code.")
                            : $"if ({childExpression} != null) {collection}.Destroy({childExpression});";
                        Writer.AddLine(remove);
                        Writer.AddRightCurlyBrackets();
                        continue;
                    }
                }
                else
                {
                    var stackArgument = drawStackVariable != null && isEntity ? $", drawStack: {drawStackVariable}" : "";
                    var idArgument = isLogic ? $"id: \"{childComponent.ID}\"" : $"\"{childComponent.ID}\"";
                    var creation = isCustom
                        ? template.GetInstanceCreationCode(childComponent, parentExpression, $"\"{EscapeString(childComponent.ID)}\"")
                            ?? throw new InvalidOperationException($"Component '{childComponent.FullName}' has no instance creation code.")
                        : $"{collection}.Create<{childComponent.FullName}>({idArgument}{stackArgument})";
                    Writer.AddLine($"{(useProperty ? "" : "var ")}{childExpression} = {creation};");
                }

                foreach (var property in childComponent.Properties)
                {
                    if (childComponent.HasPropertyOverridesFor(property.Name))
                    {
                        AddPropertyCode(property, $"{childExpression}.");
                    }
                }

                if (isEntity || isLogic)
                {
                    AddChildrenCode(childComponent, childExpression, true, ref childIndex, childNames);
                }

                var initializationCode = childComponent.Template?.GetInstanceInitializationCode(childExpression);
                if (!string.IsNullOrEmpty(initializationCode))
                    Writer.AddLine(initializationCode);

                Writer.AddRightCurlyBrackets();
            }
        }

        /// <summary>Writes the code that assigns a property's value; read-only and unnamed properties are skipped.</summary>
        /// <param name="property">The property to write.</param>
        /// <param name="prepend">Text placed before the property name, e.g. a child variable and a dot.</param>
        protected void AddPropertyCode(TypeD.Models.Data.Property property, string prepend = "")
        {
            if (string.IsNullOrEmpty(property.Name) || property.ReadOnly || !property.GenerateCode)
                return;

            Writer.AddLine($"{prepend}{property.Name} = {GetValueCode(property.Type, property.Value)};");
        }

        /// <summary>Creates the C# expression that evaluates to the given value of the given type.</summary>
        /// <param name="type">The type of the value.</param>
        /// <param name="value">The value to convert to code.</param>
        protected string GetValueCode(Type type, object value)
        {
            var valuestring = "";
            var definition = ViewModelBase.ResourceModel?.Get<IPropertyModel>()?.Get(type);
            if (value == null)
            {
                valuestring = "null";
            }
            else if (definition != null)
            {
                valuestring = definition.ToCode(value);
            }
            else if (type == typeof(bool))
            {
                valuestring = ((bool)value) ? "true" : "false";
            }
            else if(type == typeof(string))
            {
                valuestring = $"\"{(string.IsNullOrEmpty((string)value) ? "" : (string)value)}\"";
            }
            else if (type.IsPrimitive)
            {
                valuestring = value.ToString();
            }
            else if (type.IsClass || type.IsValueType)
            {
                List<string> initList = new List<string>();
                foreach (var initProperty in type.GetProperties())
                {
                    if (initProperty.CanRead && initProperty.CanWrite && initProperty.GetSetMethod(true).IsPublic)
                    {
                        var initValue = initProperty.GetValue(value);
                        initList.Add($"{initProperty.Name} = {initValue}");
                    }
                }

                valuestring = $"new {type.FullName}()";
                if (initList.Count > 0) valuestring += "{ ";
                var first = true;
                foreach (var initLine in initList)
                {
                    valuestring += $"{(first ? "" : ", ")}{initLine}";
                    first = false;
                }
                if (initList.Count > 0) valuestring += " }";
            }
            else
            {
                valuestring = value.ToString();
            }
            return valuestring;
        }
    }
}
