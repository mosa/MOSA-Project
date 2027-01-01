// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Reflection;
using System.Runtime.CompilerServices;
using Mosa.Compiler.ARM32.Transforms.BaseIR;
using Xunit;

namespace Mosa.Compiler.ARM32.xUnit;

public class ArithmeticFlagLoweringTests
{
	[Theory]
	[InlineData("add-carry-32", false, ConditionCode.Carry)]
	[InlineData("add-carry-64", true, ConditionCode.Carry)]
	[InlineData("add-overflow-32", false, ConditionCode.Overflow)]
	[InlineData("add-overflow-64", true, ConditionCode.Overflow)]
	[InlineData("sub-carry-32", false, ConditionCode.NoCarry)]
	[InlineData("sub-carry-64", true, ConditionCode.NoCarry)]
	[InlineData("sub-overflow-32", false, ConditionCode.Overflow)]
	[InlineData("sub-overflow-64", true, ConditionCode.Overflow)]
	[InlineData("mul-carry-32", false, ConditionCode.NotEqual)]
	[InlineData("mul-overflow-32", false, ConditionCode.NotEqual)]
	public void FlagIsDefinedOnBothControlFlowPaths(string operation, bool wide, ConditionCode condition)
	{
		var blocks = new BasicBlocks();
		var entry = blocks.CreateBlock();
		var registers = new VirtualRegisters(true);
		var result = wide ? registers.Allocate64() : registers.Allocate32();
		var left = wide ? registers.Allocate64() : registers.Allocate32();
		var right = wide ? registers.Allocate64() : registers.Allocate32();
		var flag = registers.Allocate32();
		var lowering = operation switch
		{
			"add-carry-32" => AddCarryOut32.Instance,
			"add-carry-64" => (BaseIRTransform)AddCarryOut64.Instance,
			"add-overflow-32" => AddOverflowOut32.Instance,
			"add-overflow-64" => AddOverflowOut64.Instance,
			"sub-carry-32" => SubCarryOut32.Instance,
			"sub-carry-64" => SubCarryOut64.Instance,
			"sub-overflow-32" => SubOverflowOut32.Instance,
			"sub-overflow-64" => SubOverflowOut64.Instance,
			"mul-carry-32" => MulCarryOut32.Instance,
			"mul-overflow-32" => MulOverflowOut32.Instance,
			_ => throw new ArgumentOutOfRangeException(nameof(operation))
		};
		var instruction = operation switch
		{
			"add-carry-32" => IR.AddCarryOut32,
			"add-carry-64" => IR.AddCarryOut64,
			"add-overflow-32" => IR.AddOverflowOut32,
			"add-overflow-64" => IR.AddOverflowOut64,
			"sub-carry-32" => IR.SubCarryOut32,
			"sub-carry-64" => IR.SubCarryOut64,
			"sub-overflow-32" => IR.SubOverflowOut32,
			"sub-overflow-64" => IR.SubOverflowOut64,
			"mul-carry-32" => IR.MulCarryOut32,
			"mul-overflow-32" => IR.MulOverflowOut32,
			_ => throw new ArgumentOutOfRangeException(nameof(operation))
		};

		if (wide)
		{
			registers.SplitOperand(result);
			registers.SplitOperand(left);
			registers.SplitOperand(right);
		}

		var method = (MethodCompiler)RuntimeHelpers.GetUninitializedObject(typeof(MethodCompiler));
		typeof(MethodCompiler).GetField("<Is32BitPlatform>k__BackingField", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(method, true);
		var transform = new Transform();
		typeof(Transform).GetProperty(nameof(Transform.MethodCompiler)).SetValue(transform, method);
		typeof(Transform).GetProperty(nameof(Transform.BasicBlocks)).SetValue(transform, blocks);
		typeof(Transform).GetProperty(nameof(Transform.VirtualRegisters)).SetValue(transform, registers);
		var context = new Context(entry.AfterFirst);
		context.SetInstruction2(instruction, result, flag, left, right);

		lowering.Transform(context, transform);

		var branch = entry.AfterFirst;
		while (!branch.IsBlockEndInstruction && branch.Instruction != ARM32.B)
			branch = branch.Next;

		Assert.Same(ARM32.B, branch.Instruction);
		Assert.Equal(condition, branch.ConditionCode);
		var otherwise = branch.Next;
		Assert.Same(ARM32.B, otherwise.Instruction);
		Assert.Equal(ConditionCode.Always, otherwise.ConditionCode);
		var set = branch.BranchTarget1.AfterFirst;
		var clear = otherwise.BranchTarget1.AfterFirst;
		Assert.Same(ARM32.Mov, set.Instruction);
		Assert.Same(flag, set.Result);
		Assert.Equal(1u, set.Operand1.ConstantUnsigned32);
		Assert.Same(ARM32.Mov, clear.Instruction);
		Assert.Same(flag, clear.Result);
		Assert.Equal(0u, clear.Operand1.ConstantUnsigned32);
		Assert.Same(set.Next.BranchTarget1, clear.Next.BranchTarget1);
	}
}
