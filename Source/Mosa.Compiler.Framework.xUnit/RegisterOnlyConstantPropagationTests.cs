// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.ARM32;
using Mosa.Compiler.Framework.Transforms.Optimizations.Manual.Propagate;
using Xunit;

namespace Mosa.Compiler.Framework.xUnit;

public sealed class RegisterOnlyConstantPropagationTests
{
	[Fact]
	public void ConstantPropagationPreservesRegisterOnlyOperands()
	{
		var blocks = new BasicBlocks();
		var block = blocks.CreateBlock();
		var registers = new VirtualRegisters(true);
		var value = registers.Allocate32();
		var address = registers.Allocate32();
		var status = registers.Allocate32();
		var context = new Context(block.AfterFirst);
		context.SetInstruction(IR.Move32, value, Operand.Constant32_0);
		var move = context.Node;
		context.AppendInstruction(Mosa.Compiler.ARM32.ARM32.Strex, ConditionCode.Always, status, address, value);
		var store = context.Node;
		context.AppendInstruction(IR.Move32, registers.Allocate32(), value);
		var ordinaryUse = context.Node;

		var matched = Move32PropagateConstant.Instance.Match(new Context(move), null);
		Assert.False(matched);

		Assert.Same(value, store.Operand2);
		Assert.Same(value, ordinaryUse.Operand1);
		Assert.False(move.IsEmpty);
	}

	[Fact]
	public void ConstantPropagationStillReplacesOrdinaryOperands()
	{
		var blocks = new BasicBlocks();
		var block = blocks.CreateBlock();
		var registers = new VirtualRegisters(true);
		var value = registers.Allocate32();
		var context = new Context(block.AfterFirst);
		context.SetInstruction(IR.Move32, value, Operand.Constant32_0);
		var move = context.Node;
		context.AppendInstruction(IR.Move32, registers.Allocate32(), value);
		var use = context.Node;
		var transform = new Context(move);

		Assert.True(Move32PropagateConstant.Instance.Match(transform, null));
		Move32PropagateConstant.Instance.Transform(transform, null);

		Assert.Same(Operand.Constant32_0, use.Operand1);
		Assert.True(move.IsNop);
	}
}
