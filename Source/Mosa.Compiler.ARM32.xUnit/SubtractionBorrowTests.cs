// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.ARM32.Transforms.BaseIR;
using Xunit;

namespace Mosa.Compiler.ARM32.xUnit;

public class SubtractionBorrowTests
{
	[Fact]
	public void SubCarryOut32ReportsBorrowRatherThanArmCarry()
	{
		var registers = new VirtualRegisters(true);
		var result = registers.Allocate32();
		var borrow = registers.Allocate32();
		var left = registers.Allocate32();
		var right = registers.Allocate32();
		var blocks = new BasicBlocks();
		var context = new Context(blocks.CreateBlock().AfterFirst);
		context.SetInstruction2(IR.SubCarryOut32, result, borrow, left, right);
		var subtraction = context.Node;
		var transform = new Transform();
		typeof(Transform).GetProperty(nameof(Transform.BasicBlocks)).SetValue(transform, blocks);

		SubCarryOut32.Instance.Transform(context, transform);
		context = new Context(subtraction);

		Assert.Same(ARM32.Sub, context.Instruction);
		Assert.True(context.Options.HasFlag(InstructionOption.SetFlags));
		Assert.Same(result, context.Result);
		Assert.Same(left, context.Operand1);
		Assert.Same(right, context.Operand2);
		AssertBorrowPaths(context.Node.Next, borrow);
	}

	[Fact]
	public void SubCarryOut64ReportsFinalBorrowAfterSubtractWithCarry()
	{
		var registers = new VirtualRegisters(true);
		var result = registers.Allocate64();
		var left = registers.Allocate64();
		var right = registers.Allocate64();
		var borrow = registers.Allocate32();
		registers.SplitOperand(result);
		registers.SplitOperand(left);
		registers.SplitOperand(right);
		var method = (MethodCompiler)System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(typeof(MethodCompiler));
		typeof(MethodCompiler).GetField("<Is32BitPlatform>k__BackingField", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).SetValue(method, true);
		var transform = new Transform();
		typeof(Transform).GetProperty("MethodCompiler").SetValue(transform, method);
		var blocks = new BasicBlocks();
		typeof(Transform).GetProperty(nameof(Transform.BasicBlocks)).SetValue(transform, blocks);
		var context = new Context(blocks.CreateBlock().AfterFirst);
		context.SetInstruction2(IR.SubCarryOut64, result, borrow, left, right);
		var subtraction = context.Node;

		SubCarryOut64.Instance.Transform(context, transform);

		Assert.Same(ARM32.Sub, subtraction.Instruction);
		Assert.True(subtraction.Options.HasFlag(InstructionOption.SetFlags));
		Assert.Same(result.Low, subtraction.Result);
		Assert.Same(left.Low, subtraction.Operand1);
		Assert.Same(right.Low, subtraction.Operand2);
		var high = subtraction.Next;
		Assert.Same(ARM32.Sbc, high.Instruction);
		Assert.True(high.Options.HasFlag(InstructionOption.SetFlags));
		Assert.Same(result.High, high.Result);
		Assert.Same(left.High, high.Operand1);
		Assert.Same(right.High, high.Operand2);
		AssertBorrowPaths(high.Next, borrow);
	}

	private static void AssertBorrowPaths(Node branch, Operand borrow)
	{
		Assert.Same(ARM32.B, branch.Instruction);
		Assert.Equal(ConditionCode.NoCarry, branch.ConditionCode);
		var otherwise = branch.Next;
		Assert.Same(ARM32.B, otherwise.Instruction);
		Assert.Equal(ConditionCode.Always, otherwise.ConditionCode);
		var set = branch.BranchTarget1.AfterFirst;
		var clear = otherwise.BranchTarget1.AfterFirst;
		Assert.Same(ARM32.Mov, set.Instruction);
		Assert.Same(borrow, set.Result);
		Assert.Equal(1u, set.Operand1.ConstantUnsigned32);
		Assert.Same(ARM32.Mov, clear.Instruction);
		Assert.Same(borrow, clear.Result);
		Assert.Equal(0u, clear.Operand1.ConstantUnsigned32);
		Assert.Same(set.Next.BranchTarget1, clear.Next.BranchTarget1);
	}
}
