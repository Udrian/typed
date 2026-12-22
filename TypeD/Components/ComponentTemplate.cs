using System;
using System.Linq;
using TypeD.Code;
using TypeD.Helpers;
using TypeD.Models.Data;

namespace TypeD.Components
{
    /// <summary>
    /// Represents a template for creating and initializing <see cref="Component"/> within a system.
    /// </summary>
    /// <remarks>This abstract class provides a base for defining component templates, including methods for 
    /// initializing <see cref="Component"/>, filtering child <see cref="Component"/>, and generating component-specific codes. Derived classes
    /// must implement the abstract methods to provide specific behavior.</remarks>
    public abstract class ComponentTemplate
    {
        // Properties
        /// <summary>
        /// Gets the code that represents the type of the component.
        /// </summary>
        public ComponentTypeCode Code { get; internal set; }
        /// <summary>
        /// Gets the component associated with the current object.
        /// </summary>
        public Component Component { get; internal set; }
        /// <summary>
        /// Gets whether this component template permits child components.
        /// </summary>
        public virtual bool CanHaveChildren => true;
        /// <summary>
        /// Gets the maximum number of instances of this component type per parent, including inherited children.
        /// A value of -1 permits any number.
        /// </summary>
        public virtual int MaxInstancesPerParent => -1;

        /// <summary>Gets whether inherited instances of this component may be changed independently.</summary>
        public virtual bool CanOverrideInInstance => true;

        /// <summary>Determines whether this component is allowed under the specified parent.</summary>
        public virtual bool CanAddToParent(Component parent) => true;

        /// <summary>Gets optional code run after a placed instance's property overrides and children are initialized.</summary>
        public virtual string GetInstanceInitializationCode(string instanceExpression) => null;

        /// <summary>Gets whether this template supplies its own child-instance lifecycle code.</summary>
        public virtual bool SupportsInstanceCreation => false;

        /// <summary>Gets the owner-scoped injection required when this component is a child.</summary>
        public virtual string ParentInjectionType => null;

        /// <summary>Gets module-specific code to create a child instance, or null for built-in child types.</summary>
        public virtual string GetInstanceCreationCode(Component instance, string parentExpression, string idExpression) => null;

        /// <summary>Gets module-specific code to look up an inherited child instance.</summary>
        public virtual string GetInstanceLookupCode(Component instance, string parentExpression, string pathExpression) => null;

        /// <summary>Gets module-specific code to destroy an inherited child instance.</summary>
        public virtual string GetInstanceRemovalCode(Component instance, string parentExpression, string instanceExpression) => null;

        // Constructors
        internal ComponentTemplate() { }

        /// <summary>
        /// Initializes the instance, preparing it for use.
        /// </summary>
        /// <remarks>This method must be called before using the instance. The specific initialization
        /// behavior depends on the derived implementation.</remarks>
        public abstract void Init();

        // Functions
        /// <summary>
        /// Filters the children of the current object based on the specified filter criteria.
        /// </summary>
        /// <remarks>This method is abstract and must be implemented by a derived class. The
        /// implementation should apply the provided filter to determine which children meet the specified
        /// criteria.</remarks>
        /// <param name="filter">An instance of <see cref="FilterHelper"/> that defines the filtering criteria to apply.</param>
        public abstract void ChildrenFilter(FilterHelper filter);

        /// <summary>
        /// Determines whether the given component may be added as a new child of <see cref="Component"/>, on top of the
        /// type rules of <see cref="ChildrenFilter"/>. Override to limit what the component accepts, e.g. the number of
        /// children of a kind. Overrides must call the base implementation to enforce the child's instance limit.
        /// It is not consulted when an existing child is reordered within its parent.
        /// </summary>
        /// <param name="child">The component that would be added.</param>
        /// <returns><see langword="true"/> if the child may be added; otherwise, <see langword="false"/>.</returns>
        public virtual bool CanAddChild(Component child)
        {
            if (!CanHaveChildren)
                return false;
            if (child.Template?.CanAddToParent(Component) == false)
                return false;
            var limit = child.Template?.MaxInstancesPerParent ?? -1;
            if (limit < -1)
                throw new InvalidOperationException($"Invalid instance limit {limit} for {child.FullName}.");
            if (limit == -1)
                return true;
            if (Component == null)
                throw new InvalidOperationException("The parent component template is not initialized.");

            var count = 0;
            for (var parent = Component; parent != null; parent = parent.BaseInheritedComponent)
                count += parent.Children.Count(existing => !existing.Removed && existing.FullName == child.FullName);
            return count < limit;
        }
    }

    /// <summary>
    /// Represents a template for creating and managing components of a specific type.
    /// </summary>
    /// <typeparam name="T">The type of the component code associated with this template. Must derive from <see cref="ComponentTypeCode"/>.</typeparam>
    public abstract class ComponentTemplate<T> : ComponentTemplate where T : ComponentTypeCode
    {
        // Properties
        /// <summary>
        /// Gets or sets the code associated with the current instance, cast to the specified type.
        /// </summary>
        /// <remarks>The setter is internal and can only be accessed within the assembly. Ensure that the
        /// base code is compatible with the specified type <typeparamref name="T"/> to avoid unexpected
        /// behavior.</remarks>
        public new T Code { get { return base.Code as T; } internal set { base.Code = value; } }

        /// <summary>
        /// Initializes the component by generating the necessary code for its operation.
        /// </summary>
        /// <remarks>This method should be called to prepare the component for use. It ensures that the
        /// required code is created based on the current state of the <see cref="Component"/> property.</remarks>
        public override void Init()
        {
            Code = Activator.CreateInstance(typeof(T), Component) as T;
        }
    }
}
