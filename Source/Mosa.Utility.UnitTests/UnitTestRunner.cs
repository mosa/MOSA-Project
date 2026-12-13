// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Utility.Configuration;

namespace Mosa.Utility.UnitTests;

public static class UnitTestRunner
{
	public static void ValidatePlatform(MosaSettings settings)
	{
		var resolved = new MosaSettings();
		resolved.SetDefaultSettings();
		resolved.Merge(settings);
		resolved.NormalizeSettings();
		resolved.ResolveDefaults();

		if (resolved.Platform != "x86")
			throw new NotSupportedException($"Bare-metal unit tests support x86 only; platform '{resolved.Platform}' is not supported. Use -x86.");
	}

	public static List<UnitTestInfo> Discover(string filter = null, bool includeFuzzy = false)
	{
		return Discovery.DiscoverUnitTests(filter, includeFuzzy);
	}

	public static List<UnitTest> Run(UnitTestEngine unitTestEngine, List<UnitTestInfo> discoveredUnitTests)
	{
		var unitTests = unitTestEngine.PrepareUnitTests(discoveredUnitTests);

		unitTestEngine.QueueUnitTests(unitTests);
		unitTestEngine.WaitUntilComplete();

		return unitTests;
	}
}
