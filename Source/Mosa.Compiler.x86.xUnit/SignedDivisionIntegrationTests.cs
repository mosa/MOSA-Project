// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.Testing;
using Xunit;

namespace Mosa.Compiler.x86.xUnit;

[Collection("Compiler pipeline")]
public class SignedDivisionIntegrationTests
{
	[Theory]
	[InlineData(7)]
	[InlineData(-7)]
	public void SignedMagicDivisionCompilesWithoutDivide(int divisor)
	{
		using var harness = new CompilerHarness("x86", new Architecture(), new SignedDivisionIrStage(divisor), maximumOptimization: true);
		harness.Compile("SignedMagicDivision", types => types.I4);
		var instructions = harness.GetInstructions("SignedMagicDivision");

		Assert.Contains(X86.Mul32, instructions);
		Assert.DoesNotContain(X86.IDiv32, instructions);
		Assert.DoesNotContain(X86.Div32, instructions);
	}
}
