// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Kernel.BareMetal.ARM32;

namespace Mosa.UnitTests.BareMetal.ARM32;

public static class Boot
{
	public static void Main() => UnitTestEngine.Run();

	public static void ForceInclude() => PlatformPlug.ForceInclude();
}
