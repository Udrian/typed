using TypeD.Code;

namespace TypeD.Models.Data.Hooks
{
    /// <summary>Fired when queued code finishes saving or is removed from the save queue.</summary>
    public class CodeSaveStateChangedHook : Hook
    {
        /// <summary>Gets or sets the affected code generator.</summary>
        public Codalyzer Code { get; set; }
    }
}
