using TypeD.Helpers;

namespace TypeD.Models.Data.Hooks
{
    /// <summary>Allows modules to modify the child filter produced for a parent component.</summary>
    public sealed class ChildrenFilterHook : Hook
    {
        /// <summary>Gets or sets the component whose children are being filtered.</summary>
        public Component Parent { get; set; }
        /// <summary>Gets the filter to modify.</summary>
        public FilterHelper Filter { get; init; }
    }
}
