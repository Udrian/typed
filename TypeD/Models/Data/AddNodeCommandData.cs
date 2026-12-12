namespace TypeD.Models.Data
{
    /// <summary>Parameters for adding a child through the node.add-child editor command.</summary>
    public class AddNodeCommandData
    {
        /// <summary>Gets or sets the destination project.</summary>
        public Project Project { get; set; }
        /// <summary>Gets or sets the parent node.</summary>
        public Component Node { get; set; }
        /// <summary>Gets or sets the component definition to add, or null to show the component picker.</summary>
        public Component Definition { get; set; }
    }
}
