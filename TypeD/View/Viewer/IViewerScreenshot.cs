using Avalonia.Media;

namespace TypeD.View.Viewer;

/// <summary>Provides a viewer frame for inclusion in an editor screenshot.</summary>
public interface IViewerScreenshot
{
    /// <summary>Captures the next rendered frame as top-down RGBA pixels.</summary>
    Task<ViewerScreenshotFrame> CaptureFrameAsync(CancellationToken cancellationToken);

    /// <summary>Temporarily supplies an image for visual-tree rendering, or clears it when null.</summary>
    void SetScreenshotImage(IImage image);
}

/// <summary>A tightly packed, top-down RGBA viewer frame.</summary>
public sealed record ViewerScreenshotFrame(int Width, int Height, byte[] Pixels);
