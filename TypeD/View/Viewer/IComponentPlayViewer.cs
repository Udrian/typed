namespace TypeD.View.Viewer
{
    /// <summary>A viewer that can hand editor input over to the loaded component.</summary>
    public interface IComponentPlayViewer : IViewer
    {
        /// <summary>Enters or leaves component play mode, clearing input from the previous mode.</summary>
        void SetComponentPlay(bool active);
    }
}
