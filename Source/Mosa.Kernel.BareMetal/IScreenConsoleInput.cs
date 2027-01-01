// Copyright (c) MOSA Project. Licensed under the New BSD License.

namespace Mosa.Kernel.BareMetal;

/// <summary>Provides line input for the active screen console.</summary>
public interface IScreenConsoleInput
{
	string ReadLine();
}
