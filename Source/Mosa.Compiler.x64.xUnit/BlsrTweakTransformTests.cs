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
	public void BlsrTweakOnlyMatchesConstants(bool is64Bit)
	{
		var registers = new VirtualRegisters(false);
		var result = is64Bit ? registers.Allocate64() : registers.Allocate32();
		var input = is64Bit ? registers.Allocate64() : registers.Allocate32();
		var context = new Context(new BasicBlocks().CreateBlock().AfterFirst);
		var instruction = is64Bit ? X64.Blsr64 : X64.Blsr32;
		var tweak = is64Bit ? (BaseTransform)Blsr64.Instance : Blsr32.Instance;
		var transform = new Transform();
		typeof(Transform).GetProperty(nameof(Transform.VirtualRegisters)).SetValue(transform, registers);

		context.SetInstruction(instruction, result, input);
		Assert.False(tweak.Match(context, transform));

		var physicalRegisters = new PhysicalRegisters(false);
		context.Operand1 = is64Bit ? physicalRegisters.Allocate64(CPURegister.R9) : physicalRegisters.Allocate32(CPURegister.R9);
		Assert.False(tweak.Match(context, transform));

		var constant = is64Bit ? Operand.Constant64_1 : Operand.Constant32_1;
		context.Operand1 = constant;
		Assert.True(tweak.Match(context, transform));
		tweak.Transform(context, transform);
		Assert.Same(is64Bit ? X64.Mov64 : X64.Mov32, context.Node.Previous.Instruction);
		Assert.Same(constant, context.Node.Previous.Operand1);
		Assert.True(context.Operand1.IsVirtualRegister);
		Assert.Equal(is64Bit, context.Operand1.IsInt64);
		Assert.Same(context.Node.Previous.Result, context.Operand1);
		Assert.False(tweak.Match(context, transform));
	}
}
