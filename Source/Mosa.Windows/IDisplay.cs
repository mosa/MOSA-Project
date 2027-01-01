// Copyright (c) MOSA Project. Licensed under the New BSD License.

namespace Mosa.Windows;

/// <summary>
/// Presents completed opaque premultiplied-ARGB pixels. Implementations own format conversion
/// and device synchronization.
/// </summary>
public interface IDisplay
{
	int Width { get; }
	int Height { get; }

	/// <summary>
	/// Presents the first <paramref name="count"/> dirty rectangles as one frame. The surface and
	/// rectangle array are borrowed and must not be modified or retained after this call returns.
	/// All reads from them must complete before returning. Rectangles are clipped to the display.
	/// The compositor serializes calls; physical scanout may still tear.
	/// </summary>
	void Present(Surface surface, Rectangle[] regions, int count);
}
