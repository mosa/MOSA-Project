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
		UnitTestRunner.ValidateArm32Selection(tests);
	}

	[Fact]
	public void AcceptsUnfilteredSuite()
	{
		var tests = UnitTestRunner.Discover();
		Assert.NotEmpty(tests);
		UnitTestRunner.ValidateArm32Selection(tests);
	}

	[Theory]
	[InlineData(nameof(ReturnLong))]
	[InlineData(nameof(FloatParameter))]
	[InlineData(nameof(FiveParameters))]
	[InlineData(nameof(VoidReturn))]
	public void AcceptsSupportedSignatures(string methodName)
	{
		var method = typeof(Arm32UnitTestSelectionTests).GetMethod(methodName);
		UnitTestRunner.ValidateArm32Selection([new UnitTestInfo { MethodInfo = method, FullMethodName = methodName }]);
	}

	[Theory]
	[InlineData(nameof(SixParameters))]
	[InlineData(nameof(ObjectParameter))]
	[InlineData(nameof(ObjectReturn))]
	[InlineData(nameof(InstanceMethod))]
	[InlineData(nameof(GenericMethod))]
	public void RejectsUnsupportedSignatures(string methodName)
	{
		var method = typeof(Arm32UnitTestSelectionTests).GetMethod(methodName);
		var test = new UnitTestInfo { MethodInfo = method, FullMethodName = methodName };
		var error = Assert.Throws<NotSupportedException>(() => UnitTestRunner.ValidateArm32Selection([test]));
		Assert.Contains(methodName, error.Message);
	}

	public static long ReturnLong() => 0;
	public static int FloatParameter(float value) => (int)value;
	public static int FiveParameters(int a, int b, int c, int d, int e) => a + b + c + d + e;
	public static void VoidReturn() { }
	public static int SixParameters(int a, int b, int c, int d, int e, int f) => a + b + c + d + e + f;
	public static int ObjectParameter(object value) => value == null ? 0 : 1;
	public static object ObjectReturn() => null;
	public int InstanceMethod() => 0;
	public static int GenericMethod<T>() => 0;
}
