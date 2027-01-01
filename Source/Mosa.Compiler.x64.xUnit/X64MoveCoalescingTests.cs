// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.Framework;
using Mosa.Compiler.x64.Transforms.Optimizations.Manual.Special;
using Xunit;

namespace Mosa.Compiler.x64.xUnit;

public class X64MoveCoalescingTests
{
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void CoalescingPreservesCopiesOfRedefinedSources(bool is64Bit)
	{
		var registers = new VirtualRegisters(false);
		var source = is64Bit ? registers.Allocate64() : registers.Allocate32();
		var result = is64Bit ? registers.Allocate64() : registers.Allocate32();
		var output = is64Bit ? registers.Allocate64() : registers.Allocate32();
		var instruction = is64Bit ? X64.Mov64 : X64.Mov32;
		BaseTransform rule = is64Bit ? Mov64Coalescing.Instance : Mov32Coalescing.Instance;
		var zero = is64Bit ? Operand.Constant64_0 : Operand.Constant32_0;
		var one = is64Bit ? Operand.Constant64_1 : Operand.Constant32_1;
		var context = new Context(new BasicBlocks().CreateBlock().AfterFirst);
		context.SetInstruction(instruction, source, zero);
		context.AppendInstruction(instruction, result, source);
		var copy = new Context(context.Node);
		context.AppendInstruction(instruction, source, one);
		context.AppendInstruction(instruction, output, result);

		Assert.False(rule.Match(copy, new Transform()));
		Assert.Same(result, context.Operand1);
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void CoalescingStillPropagatesSingleDefinitionSources(bool is64Bit)
	{
		var registers = new VirtualRegisters(false);
		var source = is64Bit ? registers.Allocate64() : registers.Allocate32();
		var result = is64Bit ? registers.Allocate64() : registers.Allocate32();
		var output = is64Bit ? registers.Allocate64() : registers.Allocate32();
		var instruction = is64Bit ? X64.Mov64 : X64.Mov32;
		BaseTransform rule = is64Bit ? Mov64Coalescing.Instance : Mov32Coalescing.Instance;
		var context = new Context(new BasicBlocks().CreateBlock().AfterFirst);
		context.SetInstruction(instruction, source, is64Bit ? Operand.Constant64_1 : Operand.Constant32_1);
		context.AppendInstruction(instruction, result, source);
		var copy = new Context(context.Node);
		context.AppendInstruction(instruction, output, result);

		var transform = new Transform();
		Assert.True(rule.Match(copy, transform));
		rule.Transform(copy, transform);
		Assert.Same(source, context.Operand1);
		Assert.True(copy.Node.IsEmpty);
	}
}
