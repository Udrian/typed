using Avalonia.Controls;
using System.ComponentModel;

namespace TypeD.Models.Data.Hooks
{
    /// <summary>Requests a module-provided preview control for project content.</summary>
    public sealed class ContentPreviewHook : Hook
    {
        /// <summary>Gets the presentation requested by the editor.</summary>
        public ContentPreviewPresentation Presentation { get; init; }
        /// <summary>Gets the content type, when known from a property.</summary>
        public Type ContentType { get; init; }
        /// <summary>Gets the current absolute file path, which may change between invocations.</summary>
        public Func<string> GetPath { get; init; }
        /// <summary>Gets an optional source notifying when the path changes.</summary>
        public INotifyPropertyChanged PathSource { get; init; }
        /// <summary>Gets or sets the preview control supplied by a module.</summary>
        public Control Result { get; set; }
    }

    /// <summary>Identifies where a content preview is displayed.</summary>
    public enum ContentPreviewPresentation
    {
        /// <summary>A menu item in the content panel.</summary>
        Menu,
        /// <summary>A compact control alongside a content property.</summary>
        Inline,
        /// <summary>Full controls in the content selection dialog.</summary>
        Selector
    }
}
