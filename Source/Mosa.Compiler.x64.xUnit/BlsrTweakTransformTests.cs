// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.Framework;
using Mosa.Compiler.x64.Transforms.Tweak;
using Xunit;

namespace Mosa.Compiler.x64.xUnit;

public class BlsrTweakTransformTests
{
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void BlsrTweakOnlyMatchesNonVirtualInputs(bool is64Bit)
	{
		var registers = new VirtualRegisters(false);
		var result = is64Bit ? registers.Allocate64() : registers.Allocate32();
		var input = is64Bit ? registers.Allocate64() : registers.Allocate32();
		var context = new Context(new BasicBlocks().CreateBlock().AfterFirst);
		var instruction = is64Bit ? X64.Blsr64 : X64.Blsr32;
		var tweak = is64Bit ? (BaseTransform)Blsr64.Instance : Blsr32.Instance;
		var transform = new Transform();

		context.SetInstruction(instruction, result, input);
		Assert.False(tweak.Match(context, transform));

		context.Operand1 = is64Bit ? Operand.Constant64_1 : Operand.Constant32_1;
		Assert.True(tweak.Match(context, transform));
	}
}
