// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Reflection;
using Xunit;
using ARM64Instructions = Mosa.Compiler.ARM64.ARM64;

namespace Mosa.Compiler.ARM64.xUnit;

public sealed class Arm64CompareExchangeLoweringTests
{
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void CompareExchangeBuildsWidthCorrectRetryAndMismatchPaths(bool is64Bit)
	{
		var blocks = new BasicBlocks();
		var entry = blocks.CreateBlock();
		blocks.CreateBlock();
		var registers = new VirtualRegisters(false);
		var result = is64Bit ? registers.Allocate64() : registers.Allocate32();
		var address = registers.Allocate64();
		var value = is64Bit ? registers.Allocate64() : registers.Allocate32();
		var comparand = is64Bit ? registers.Allocate64() : registers.Allocate32();
		var call = entry.AfterFirst;
		new Context(call).SetInstruction(IR.IntrinsicMethodCall, result, address, value, comparand);
		new Context(call).AppendInstruction(IR.Jmp, blocks[1]);
		var transform = CreateTransform(blocks, registers);
		var handler = typeof(ARM64Instructions).Assembly.GetType("Mosa.Compiler.ARM64.Intrinsic.IntrinsicMethods")
			.GetMethod(is64Bit ? "AtomicCompareExchange64" : "AtomicCompareExchange32", BindingFlags.NonPublic | BindingFlags.Static);

		handler.Invoke(null, [new Context(call), transform]);

		Assert.Equal(6, blocks.Count);
		var retry = Find(entry, ARM64Instructions.B).BranchTarget1;
		Assert.Equal(ARM64Instructions.Dmb, retry.AfterFirst.Instruction);
		var loadInstruction = is64Bit ? ARM64Instructions.Ldxr64 : ARM64Instructions.Ldxr32;
		var storeInstruction = is64Bit ? ARM64Instructions.Stxr64 : ARM64Instructions.Stxr32;
		var load = Find(retry, loadInstruction);
		var compare = load.Next;
		var mismatchBranch = compare.Next;
		var store = mismatchBranch.Next;
		var statusCompare = store.Next;
		var storeFailedBranch = statusCompare.Next;
		var successBranch = storeFailedBranch.Next.Next.Next;
		var continuation = successBranch.BranchTarget1;
		var mismatch = mismatchBranch.BranchTarget1;
		var storeFailed = storeFailedBranch.BranchTarget1;
		Assert.Equal(ARM64Instructions.B, entry.AfterFirst.Instruction);
		Assert.Equal(is64Bit ? ARM64Instructions.Cmp64 : ARM64Instructions.Cmp32, compare.Instruction);
		Assert.Equal(ARM64Instructions.BCond, mismatchBranch.Instruction);
		Assert.Equal(ConditionCode.NotEqual, mismatchBranch.ConditionCode);
		Assert.Equal(storeInstruction, store.Instruction);
		Assert.True(store.Instruction.HasEarlyClobberResult);
		Assert.Equal(ConditionCode.NotEqual, storeFailedBranch.ConditionCode);
		Assert.Equal(ARM64Instructions.Clrex, storeFailed.AfterFirst.Instruction);
		Assert.Equal(ARM64Instructions.Yield, storeFailed.AfterFirst.Next.Instruction);
		Assert.Same(retry, Find(storeFailed, ARM64Instructions.B).BranchTarget1);
		Assert.Equal(ARM64Instructions.Clrex, mismatch.AfterFirst.Instruction);
		Assert.Same(result, Find(mismatch, is64Bit ? ARM64Instructions.Mov64 : ARM64Instructions.Mov32).Result);
		Assert.Same(continuation, Find(mismatch, ARM64Instructions.B).BranchTarget1);
	}

	[Fact]
	public void ConstantOperandsDominateRetryAndExclusiveAccessUsesRegisters()
	{
		var blocks = new BasicBlocks();
		var entry = blocks.CreateBlock();
		blocks.CreateBlock();
		var registers = new VirtualRegisters(false);
		var result = registers.Allocate64();
		var call = entry.AfterFirst;
		new Context(call).SetInstruction(IR.IntrinsicMethodCall, result,
			Operand.CreateConstant64(0x1000), Operand.Constant64_1, Operand.Constant64_0);
		new Context(call).AppendInstruction(IR.Jmp, blocks[1]);
		var transform = CreateTransform(blocks, registers);
		var handler = typeof(ARM64Instructions).Assembly.GetType("Mosa.Compiler.ARM64.Intrinsic.IntrinsicMethods")
			.GetMethod("AtomicCompareExchange64", BindingFlags.NonPublic | BindingFlags.Static);

		handler.Invoke(null, [new Context(call), transform]);

		var branch = Find(entry, ARM64Instructions.B);
		var retry = branch.BranchTarget1;
		var load = Find(retry, ARM64Instructions.Ldxr64);
		var store = Find(retry, ARM64Instructions.Stxr64);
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
