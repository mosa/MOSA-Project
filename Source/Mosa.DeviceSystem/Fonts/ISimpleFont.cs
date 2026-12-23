// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.DeviceSystem.Graphics;

namespace Mosa.DeviceSystem.Fonts;

/// <summary>
/// An interface for simple bitmap fonts. It provides access to the name, dimensions, size, and supported charset,
/// and allows drawing characters using the DrawChar() and DrawString() methods. Use CalculateWidth() and
/// CalculateHeight() to determine the dimensions of characters and strings.
/// </summary>
public interface ISimpleFont
{
	string Name { get; }

	uint Width { get; }

	uint Height { get; }

	uint Size { get; }

	string Charset { get; }

	void DrawChar(FrameBuffer32 frameBuffer, uint color, uint x, uint y, char c);

	void DrawString(FrameBuffer32 frameBuffer, uint color, uint x, uint y, string text);

	uint CalculateWidth(char c);

	uint CalculateWidth(string s);

	uint CalculateHeight(char c);
}
