using TypeD.Code;

namespace TypeD.Models.Data.Hooks
{
    /// <summary>Fired when code generation is queued for a project save.</summary>
    public class CodeSaveQueuedHook : Hook
    {
        /// <summary>Gets or sets the queued code generator.</summary>
        public Codalyzer Code { get; set; }
    }
}
