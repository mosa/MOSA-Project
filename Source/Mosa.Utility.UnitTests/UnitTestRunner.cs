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

		if (resolved.Platform != "x86" && resolved.Platform != "x64" && resolved.Platform != "ARM32" && resolved.Platform != "ARM64")
			throw new NotSupportedException($"Bare-metal unit tests support x86, x64, ARM32, and ARM64 only; platform '{resolved.Platform}' is not supported.");
	}

	public static void ValidateARM32Selection(IEnumerable<UnitTestInfo> tests) => ValidateARMSelection(tests, "ARM32");

	public static void ValidateARMSelection(IEnumerable<UnitTestInfo> tests, string platform)
	{
		foreach (var test in tests)
		{
			var method = test.MethodInfo;
			if (!method.IsStatic || method.ContainsGenericParameters || (method.ReturnType != typeof(void) && !IsARM32ScalarType(method.ReturnType))
				|| method.GetParameters().Length > 5 || method.GetParameters().Any(parameter => !IsARM32ScalarType(parameter.ParameterType)))
				throw new NotSupportedException($"{platform} supports only static methods with scalar or void returns and up to five scalar parameters: {test.FullMethodName}");
		}
	}

	private static bool IsARM32ScalarType(Type type) => type == typeof(bool) || type == typeof(char)
		|| type == typeof(sbyte) || type == typeof(byte) || type == typeof(short) || type == typeof(ushort)
		|| type == typeof(int) || type == typeof(uint) || type == typeof(long) || type == typeof(ulong)
		|| type == typeof(float) || type == typeof(double);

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
