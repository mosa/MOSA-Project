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

		if (resolved.Platform != "x86" && resolved.Platform != "x64" && resolved.Platform != "ARM32")
			throw new NotSupportedException($"Bare-metal unit tests support x86, x64, and ARM32 only; platform '{resolved.Platform}' is not supported.");
	}

	public static void ValidateArm32Selection(string filter, IEnumerable<UnitTestInfo> tests)
	{
		if (string.IsNullOrWhiteSpace(filter))
			throw new NotSupportedException("ARM32 requires a test filter selecting supported methods.");

		foreach (var test in tests)
		{
			var method = test.MethodInfo;
			if (!method.IsStatic || method.ContainsGenericParameters || (method.ReturnType != typeof(void) && !IsArm32IntegerType(method.ReturnType))
				|| method.GetParameters().Length > 5 || method.GetParameters().Any(parameter => !IsArm32IntegerType(parameter.ParameterType)))
				throw new NotSupportedException($"ARM32 supports only static methods with integer/boolean/char or void returns and up to five integer/boolean/char parameters: {test.FullMethodName}");
		}
	}

	private static bool IsArm32IntegerType(Type type) => type == typeof(bool) || type == typeof(char)
		|| type == typeof(sbyte) || type == typeof(byte) || type == typeof(short) || type == typeof(ushort)
		|| type == typeof(int) || type == typeof(uint) || type == typeof(long) || type == typeof(ulong);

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
