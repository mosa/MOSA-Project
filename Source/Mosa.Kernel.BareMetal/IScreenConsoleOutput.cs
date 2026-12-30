// Copyright (c) MOSA Project. Licensed under the New BSD License.

namespace Mosa.Kernel.BareMetal;

/// <summary>Receives the byte stream produced by <see cref="ScreenConsole"/>.</summary>
public interface IScreenConsoleOutput
{
	void Write(byte value);

	void Write(string text);
}
