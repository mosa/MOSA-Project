// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Reflection;
using Mosa.BareMetal.TestWorld.x64;
using Mosa.UnitTests;
using Mosa.UnitTests.FlowControl;
using Xunit;

namespace Mosa.Utility.UnitTests.xUnit;

public class ExceptionFilterSerialProbeTests
{
	[Fact]
	public void ProbeCoversEveryExceptionFilterFixtureWithHostCorrectResults()
	{
		Mosa.Kernel.BareMetal.Debug.Lines.Clear();
		ExceptionFilterSerialProbe.Run();
		var expected = typeof(ExceptionFilterTests).GetMethods(BindingFlags.Public | BindingFlags.Static)
			.Where(method => method.IsDefined(typeof(MosaUnitTestAttribute), false))
			.Select(method => method.Name).OrderBy(name => name).ToArray();
		var actual = Mosa.Kernel.BareMetal.Debug.Lines
			.Where(line => line.StartsWith("exception_filter.passed name=", StringComparison.Ordinal))
			.Select(line => line.Substring("exception_filter.passed name=".Length)).OrderBy(name => name).ToArray();

		Assert.Equal(expected, actual);
		Assert.Contains($"exception_filter.completed passed={expected.Length}", Mosa.Kernel.BareMetal.Debug.Lines);
		Assert.Contains("##PASS##", Mosa.Kernel.BareMetal.Debug.Lines);
	}
}
