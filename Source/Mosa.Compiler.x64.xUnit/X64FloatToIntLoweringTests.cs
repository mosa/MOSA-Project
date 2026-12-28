// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.Framework;
using Mosa.Compiler.x64.Transforms.BaseIR;
using Mosa.Compiler.x64.Transforms.RuntimeCall;
using Xunit;

namespace Mosa.Compiler.x64.xUnit;

public sealed class X64FloatToIntLoweringTests
{
	[Fact]
	public void FloatToIntConversionsHaveOnlyRuntimeCallLowerings()
	{
		var instructions = new[]
		{
			IR.ConvertR4ToI32, IR.ConvertR4ToI64, IR.ConvertR4ToU32, IR.ConvertR4ToU64,
			IR.ConvertR8ToI32, IR.ConvertR8ToI64, IR.ConvertR8ToU32, IR.ConvertR8ToU64,
		};

		foreach (var instruction in instructions)
		{
			Assert.Single(RuntimeCallTransforms.List, transform => transform.Instruction == instruction);
			Assert.DoesNotContain(IRTransforms.List, transform => transform.Instruction == instruction);
		}
	}
}
