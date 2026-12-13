// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System;
using Mosa.Kernel.BareMetal;
using Mosa.UnitTests.Basic;

namespace Mosa.BareMetal.TestWorld.ARM32;

public static class Boot
{
	public static void Main()
	{
		Console.WriteLine("MOSA ARM32 TestWorld");

		var passed = CallOrderTests.CallOrderI4I4_2(1, 2) == 21
			&& CallOrderTests.CallOrderI4I4I4(1, 2, 3)
			&& CallOrderTests.CallOrderI4I4I4I4(1, 2, 3, 4)
			&& CallOrderTests.CallOrderI8I8I8I8(1, 2, 3, 4);

		if (passed)
		{
			Console.WriteLine("##ARM32-TESTS-PASSED##");
			Console.WriteLine("##PASS##");
		}
		else
		{
			Console.WriteLine("##ARM32-TESTS-FAILED##");
		}

		while (true)
		{ }
	}

	public static void ForceInclude()
	{
		Mosa.Kernel.BareMetal.ARM32.PlatformPlug.ForceInclude();
	}
}
