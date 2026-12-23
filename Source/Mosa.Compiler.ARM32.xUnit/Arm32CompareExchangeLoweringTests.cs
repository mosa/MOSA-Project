// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Reflection;
using Xunit;
using ARM32Instructions = Mosa.Compiler.ARM32.ARM32;

namespace Mosa.Compiler.ARM32.xUnit;

public sealed class Arm32CompareExchangeLoweringTests
{
	[Fact]
	public void CompareExchangeBuildsRetryAndMismatchPaths()
	{
		var blocks = new BasicBlocks();
		var entry = blocks.CreateBlock();
		blocks.CreateBlock();
		var registers = new VirtualRegisters(true);
		var result = registers.Allocate32();
		var address = registers.Allocate32();
		var value = registers.Allocate32();
		var comparand = registers.Allocate32();
		var call = entry.AfterFirst;
		new Context(call).SetInstruction(IR.IntrinsicMethodCall, result, address, value, comparand);
		new Context(call).AppendInstruction(IR.Jmp, blocks[1]);
		var transform = CreateTransform(blocks, registers);
		var handler = typeof(ARM32Instructions).Assembly.GetType("Mosa.Compiler.ARM32.Intrinsic.IntrinsicMethods")
			.GetMethod("AtomicCompareExchange32", BindingFlags.NonPublic | BindingFlags.Static);

		handler.Invoke(null, [new Context(call), transform]);

		Assert.Equal(6, blocks.Count);
		var retry = Find(entry, ARM32Instructions.B).BranchTarget1;
		Assert.Equal(ARM32Instructions.Dmb, retry.AfterFirst.Instruction);
		var load = Find(retry, ARM32Instructions.Ldrex);
		var compare = load.Next;
		var mismatchBranch = compare.Next;
		var store = mismatchBranch.Next;
		var statusCompare = store.Next;
		var storeFailedBranch = statusCompare.Next;
		var successBranch = storeFailedBranch.Next.Next.Next;
		var continuation = successBranch.BranchTarget1;
		var mismatch = mismatchBranch.BranchTarget1;
		var storeFailed = storeFailedBranch.BranchTarget1;
		Assert.Equal(ARM32Instructions.B, entry.AfterFirst.Instruction);
		Assert.Equal(ARM32Instructions.Cmp, compare.Instruction);
		Assert.Equal(ConditionCode.NotEqual, mismatchBranch.ConditionCode);
		Assert.Equal(ARM32Instructions.Strex, store.Instruction);
		Assert.True(store.Instruction.HasEarlyClobberResult);
		Assert.Equal(ConditionCode.NotEqual, storeFailedBranch.ConditionCode);
		Assert.Equal(ARM32Instructions.Clrex, storeFailed.AfterFirst.Instruction);
		Assert.Equal(ARM32Instructions.Yield, storeFailed.AfterFirst.Next.Instruction);
		Assert.Same(retry, Find(storeFailed, ARM32Instructions.B).BranchTarget1);
		Assert.Equal(ARM32Instructions.Clrex, mismatch.AfterFirst.Instruction);
		Assert.Same(result, Find(mismatch, ARM32Instructions.Mov).Result);
		Assert.Same(continuation, Find(mismatch, ARM32Instructions.B).BranchTarget1);
	}

	[Fact]
	public void ConstantOperandsDominateRetryAndExclusiveAccessUsesRegisters()
	{
		var blocks = new BasicBlocks();
		var entry = blocks.CreateBlock();
		blocks.CreateBlock();
		var registers = new VirtualRegisters(true);
		var result = registers.Allocate32();
		var call = entry.AfterFirst;
		new Context(call).SetInstruction(IR.IntrinsicMethodCall, result,
			Operand.CreateConstant32(0x1000), Operand.Constant32_1, Operand.Constant32_0);
		new Context(call).AppendInstruction(IR.Jmp, blocks[1]);
		var transform = CreateTransform(blocks, registers);
		var handler = typeof(ARM32Instructions).Assembly.GetType("Mosa.Compiler.ARM32.Intrinsic.IntrinsicMethods")
			.GetMethod("AtomicCompareExchange32", BindingFlags.NonPublic | BindingFlags.Static);

		handler.Invoke(null, [new Context(call), transform]);

		var branch = Find(entry, ARM32Instructions.B);
		var retry = branch.BranchTarget1;
		var load = Find(retry, ARM32Instructions.Ldrex);
		var store = Find(retry, ARM32Instructions.Strex);
		Assert.True(load.Operand1.IsVirtualRegister);
		Assert.True(store.Operand1.IsVirtualRegister);
		Assert.True(store.Operand2.IsVirtualRegister);
		Assert.Same(load.Operand1, store.Operand1);
		var materialization = entry.AfterFirst;
		while (materialization != branch)
		{
			Assert.NotSame(retry, materialization.Block);
			Assert.True(materialization.Result == null || materialization.Result.IsVirtualRegister);
			materialization = materialization.Next;
		}
	}

	private static Node Find(BasicBlock block, BaseInstruction instruction)
	{
		for (var node = block.AfterFirst; !node.IsBlockEndInstruction; node = node.Next)
			if (node.Instruction == instruction)
				return node;
		throw new Xunit.Sdk.XunitException($"Instruction {instruction} not found in {block}");
	}

	private static Transform CreateTransform(BasicBlocks blocks, VirtualRegisters registers)
	{
		var transform = new Transform();
		typeof(Transform).GetProperty(nameof(Transform.BasicBlocks)).SetValue(transform, blocks);
		typeof(Transform).GetProperty(nameof(Transform.VirtualRegisters)).SetValue(transform, registers);
		return transform;
	}
}
