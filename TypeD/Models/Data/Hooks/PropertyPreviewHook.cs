namespace TypeD.Models.Data.Hooks
{
    /// <summary>Tracks a display-only property preview request and its evaluated values.</summary>
    public sealed class PropertyPreviewHook : Hook
    {
        /// <summary>Gets or sets the project containing the preview.</summary>
        public Project Project { get; set; }
        /// <summary>Gets or sets the component controlling the preview.</summary>
        public Component Source { get; set; }
        /// <summary>Gets or sets the unique request identifier.</summary>
        public Guid RequestId { get; set; }
        /// <summary>Gets or sets whether preview is active.</summary>
        public bool Active { get; set; }
        /// <summary>Gets or sets evaluated values; null identifies a request rather than a response.</summary>
        public IReadOnlyDictionary<Component, IReadOnlyDictionary<string, object>> Values { get; set; }
    }
}
