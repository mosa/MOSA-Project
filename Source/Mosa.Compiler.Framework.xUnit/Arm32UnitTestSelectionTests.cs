// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Utility.UnitTests;
using Xunit;

namespace Mosa.Compiler.Framework.xUnit;

public class Arm32UnitTestSelectionTests
{
	[Fact]
	public void AcceptsSupportedSelectedMethods()
	{
		var tests = UnitTestRunner.Discover("Arm32RunnerTests");
		Assert.NotEmpty(tests);
		UnitTestRunner.ValidateArm32Selection("Arm32RunnerTests", tests);
	}

	[Fact]
	public void RejectsMissingFilter()
	{
		var error = Assert.Throws<NotSupportedException>(() => UnitTestRunner.ValidateArm32Selection(null, []));
		Assert.Contains("requires a test filter", error.Message);
	}

	[Theory]
	[InlineData(nameof(ReturnLong))]
	[InlineData(nameof(FloatParameter))]
	[InlineData(nameof(FiveParameters))]
	[InlineData(nameof(VoidReturn))]
	public void RejectsUnsupportedSignatures(string methodName)
	{
		var method = typeof(Arm32UnitTestSelectionTests).GetMethod(methodName);
		var test = new UnitTestInfo { MethodInfo = method, FullMethodName = methodName };
		var error = Assert.Throws<NotSupportedException>(() => UnitTestRunner.ValidateArm32Selection("selected", [test]));
		Assert.Contains(methodName, error.Message);
	}

	public static long ReturnLong() => 0;
	public static int FloatParameter(float value) => (int)value;
	public static int FiveParameters(int a, int b, int c, int d, int e) => a + b + c + d + e;
	public static void VoidReturn() { }
}
