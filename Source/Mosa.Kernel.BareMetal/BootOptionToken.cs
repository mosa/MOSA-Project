// Copyright (c) MOSA Project. Licensed under the New BSD License.

namespace Mosa.Kernel.BareMetal;

internal static class BootOptionToken
{
	internal static bool IsDelimiter(byte value) => value == 0 || value == (byte)',' || value == (byte)' ' || value == (byte)'\t';
}
