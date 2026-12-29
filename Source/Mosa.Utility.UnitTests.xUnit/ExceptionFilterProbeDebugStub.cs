// Copyright (c) MOSA Project. Licensed under the New BSD License.

namespace Mosa.Kernel.BareMetal;

internal static class Debug
{
	public static List<string> Lines { get; } = new();

	public static void WriteLine(string line) => Lines.Add(line);

	public static void Fatal() => throw new InvalidOperationException("Exception-filter serial probe failed.");
}
