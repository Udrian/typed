using TypeD.View;

namespace TypeD.Models.Data.Hooks
{
    /// <summary>Requests that an already open panel be brought into view.</summary>
    public class PanelRevealRequestedHook : Hook
    {
        /// <summary>Gets or sets the panel to reveal.</summary>
        public Panel Panel { get; set; }
    }
}
