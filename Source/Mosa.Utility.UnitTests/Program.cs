// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.Platforms;

namespace Mosa.Utility.UnitTests;

internal static class Program
{
	private static void Main(string[] args)
	{
		if (args.Length > 0 && args[0] == QemuSupervisor.Command)
		{
			Environment.ExitCode = QemuSupervisor.Run(args);
			return;
		}

		RegisterPlatforms();

		var unitTestSystem = new UnitTestSystem();
		var returnCode = unitTestSystem.Start(args);

		Environment.Exit(returnCode);
	}

	private static void RegisterPlatforms()
	{
		PlatformRegistrations.Register();
	}
}
