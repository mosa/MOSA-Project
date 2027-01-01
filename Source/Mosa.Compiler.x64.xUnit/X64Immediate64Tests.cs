// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.Framework;
using Mosa.Compiler.x64.Transforms.Optimizations.Auto;
using Mosa.Compiler.x64.Transforms.Optimizations.Manual.Rewrite;
using Mosa.Compiler.x64.Transforms.Tweak;
using ConstantMove = Mosa.Compiler.x64.Transforms.Optimizations.Auto.ConstantMove;
using Lea64Join = Mosa.Compiler.x64.Transforms.Optimizations.Auto.Lea.Lea64Join;
using Xunit;

namespace Mosa.Compiler.x64.xUnit;

public class X64Immediate64Tests
{
	private static readonly BaseImmediate64[] ImmediateTransforms =
	[
		Add64Immediate.Instance, Adc64Immediate.Instance,
		Sub64Immediate.Instance, Sbb64Immediate.Instance,
		And64Immediate.Instance, Or64Immediate.Instance, Xor64Immediate.Instance,
		Cmp64Immediate.Instance, Test64Immediate.Instance,
	];

	private static readonly BaseTransform[] ConstantMoveTransforms =
	[
		ConstantMove.Add64.Instance, ConstantMove.Sub64.Instance, ConstantMove.And64.Instance,
		ConstantMove.Or64.Instance, ConstantMove.Xor64.Instance,
	];

	[Fact]
	public void EveryConstantMoveTransformIsRegisteredForItsInstruction()
	{
		BaseInstruction[] instructions = [X64.Add64, X64.Sub64, X64.And64, X64.Or64, X64.Xor64];
		Assert.Equal(instructions.Length, ConstantMoveTransforms.Length);
		for (var index = 0; index < instructions.Length; index++)
		{
			Assert.Same(instructions[index], ConstantMoveTransforms[index].Instruction);
			Assert.Contains(ConstantMoveTransforms[index], AutoTransforms.List);
		}
		Assert.Contains(Lea64Join.Instance, AutoTransforms.List);
	}

	[Fact]
	public void EveryImmediateTransformIsRegisteredForItsInstruction()
	{
		BaseInstruction[] instructions = [X64.Add64, X64.Adc64, X64.Sub64, X64.Sbb64, X64.And64, X64.Or64, X64.Xor64, X64.Cmp64, X64.Test64];
		Assert.Equal(instructions.Length, ImmediateTransforms.Length);
		for (var index = 0; index < instructions.Length; index++)
		{
			Assert.Same(instructions[index], ImmediateTransforms[index].Instruction);
			Assert.Contains(ImmediateTransforms[index], TweakTransforms.List);
		}
	}

	[Theory]
	[InlineData(0L, true)]
	[InlineData(-1L, true)]
	[InlineData((long)int.MinValue, true)]
	[InlineData((long)int.MaxValue, true)]
	[InlineData((long)int.MinValue - 1, false)]
	[InlineData((long)int.MaxValue + 1, false)]
	[InlineData((long)uint.MaxValue, false)]
	[InlineData(long.MinValue, false)]
	[InlineData(long.MaxValue, false)]
	public void LegalizationMaterializesOnlyNonEncodableValues(long value, bool fits)
	{
		foreach (var rule in ImmediateTransforms)
		{
			var registers = new VirtualRegisters(false);
			var left = registers.Allocate64();
			var constant = Operand.CreateConstant64(value);
			var node = new BasicBlocks().CreateBlock().AfterFirst;
			var context = new Context(node);
			var result = rule.Instruction == X64.Cmp64 || rule.Instruction == X64.Test64 ? null : registers.Allocate64();
			context.SetInstruction(rule.Instruction, result, left, constant);
			var transform = new Transform();
			typeof(Transform).GetProperty(nameof(Transform.VirtualRegisters)).SetValue(transform, registers);
			Assert.Equal(!fits, rule.Match(context, transform));
			if (!fits)
			{
				rule.Transform(context, transform);
				Assert.Same(X64.Mov64, node.Previous.Instruction);
				Assert.Same(constant, node.Previous.Operand1);
				Assert.Same(node.Previous.Result, node.Operand2);
				Assert.False(rule.Match(context, transform));
			}
			Assert.Same(left, node.Operand1);
			Assert.Same(result, node.Result);
		}
	}

	[Theory]
	[InlineData(0L, true)]
	[InlineData(-1L, true)]
	[InlineData((long)int.MinValue, true)]
	[InlineData((long)int.MaxValue, true)]
	[InlineData((long)int.MinValue - 1, false)]
	[InlineData((long)int.MaxValue + 1, false)]
	[InlineData(0x7ff0000000000000L, false)]
	[InlineData(0x0010000000000000L, false)]
	public void ConstantMoveOptimizationOnlyFoldsEncodableValues(long value, bool fits)
	{
		foreach (var rule in ConstantMoveTransforms)
		{
			var registers = new VirtualRegisters(false);
			var left = registers.Allocate64();
			var loaded = registers.Allocate64();
			var result = registers.Allocate64();
			var constant = Operand.CreateConstant64(value);
			var context = new Context(new BasicBlocks().CreateBlock().AfterFirst);
			context.SetInstruction(X64.Mov64, loaded, constant);
			context.AppendInstruction(rule.Instruction, result, left, loaded);
			var operation = new Context(context.Node);
			context.AppendInstruction(X64.Ret);
			var transform = new Transform();
			typeof(Transform).GetProperty(nameof(Transform.Window)).SetValue(transform, 10);
			Assert.Equal(fits, rule.Match(operation, transform));
			if (fits)
			{
				rule.Transform(operation, transform);
				Assert.Same(constant, operation.Operand2);
			}
		}
	}

	[Fact]
	public void ConstantMoveOptimizationPreservesLiveFlags()
	{
		foreach (var rule in ConstantMoveTransforms)
		{
			var registers = new VirtualRegisters(false);
			var left = registers.Allocate64();
			var loaded = registers.Allocate64();
			var result = registers.Allocate64();
			var condition = registers.Allocate32();
			var context = new Context(new BasicBlocks().CreateBlock().AfterFirst);
			context.SetInstruction(X64.Mov64, loaded, Operand.Constant64_1);
			context.AppendInstruction(rule.Instruction, result, left, loaded);
			var operation = new Context(context.Node);
			context.AppendInstruction(X64.CMov32, ConditionCode.NotEqual, condition, condition, condition);
			context.AppendInstruction(X64.Ret);
			var transform = new Transform();
			typeof(Transform).GetProperty(nameof(Transform.Window)).SetValue(transform, 10);

			Assert.False(rule.Match(operation, transform));
		}
	}

	[Fact]
	public void ConstantMove32StillFoldsFullWidthImmediate()
	{
		BaseTransform[] rules = [ConstantMove.Add32.Instance, ConstantMove.Sub32.Instance, ConstantMove.And32.Instance, ConstantMove.Or32.Instance, ConstantMove.Xor32.Instance];
		foreach (var rule in rules)
		{
			var registers = new VirtualRegisters(false);
			var left = registers.Allocate32();
			var loaded = registers.Allocate32();
			var result = registers.Allocate32();
			var constant = Operand.CreateConstant32(uint.MaxValue);
			var context = new Context(new BasicBlocks().CreateBlock().AfterFirst);
			context.SetInstruction(X64.Mov32, loaded, constant);
			context.AppendInstruction(rule.Instruction, result, left, loaded);
			var operation = new Context(context.Node);
			context.AppendInstruction(X64.Ret);
			var transform = new Transform();
			typeof(Transform).GetProperty(nameof(Transform.Window)).SetValue(transform, 10);

			Assert.Contains(rule, AutoTransforms.List);
			Assert.True(rule.Match(operation, transform));
			rule.Transform(operation, transform);
			Assert.Same(constant, operation.Operand2);
		}
	}

	[Theory]
	[InlineData((long)int.MinValue - 1, false, false)]
	[InlineData((long)int.MinValue, true, false)]
	[InlineData((long)int.MaxValue, true, true)]
	[InlineData((long)int.MaxValue + 1, false, true)]
	[InlineData((long)int.MaxValue + 2, false, false)]
	public void LeaRewritesRespectSignedDisplacementRange(long value, bool add, bool sub)
	{
		var registers = new VirtualRegisters(false);
		var left = registers.Allocate64();
		var result = registers.Allocate64();
		var context = new Context(new BasicBlocks().CreateBlock().AfterFirst);
		context.SetInstruction(X64.Add64, result, left, Operand.CreateConstant64(value));
		var operation = new Context(context.Node);
		context.AppendInstruction(X64.Ret);
		var transform = new Transform();
		typeof(Transform).GetProperty(nameof(Transform.Window)).SetValue(transform, 10);
		Assert.Equal(add, Add64ToLea64.Instance.Match(operation, transform));
		operation.ReplaceInstruction(X64.Sub64);
		Assert.Equal(sub, Sub64ToLea64.Instance.Match(operation, transform));
	}

	[Theory]
	[InlineData(int.MaxValue, 0, true)]
	[InlineData(int.MaxValue, 1, false)]
	[InlineData(int.MinValue, -1, false)]
	[InlineData(int.MinValue, 1, true)]
	[InlineData(-2, 1, true)]
	[InlineData(int.MaxValue, -int.MaxValue, true)]
	[InlineData(int.MinValue, int.MaxValue, true)]
	public void LeaJoinChecksCombinedSignedDisplacement(int first, int second, bool fits)
	{
		var registers = new VirtualRegisters(false);
		var left = registers.Allocate64();
		var middle = registers.Allocate64();
		var result = registers.Allocate64();
		var context = new Context(new BasicBlocks().CreateBlock().AfterFirst);
		context.SetInstruction(X64.Lea64, middle, left, Operand.Constant64_0, Operand.Constant64_1, Operand.CreateConstant32(first));
		context.AppendInstruction(X64.Lea64, result, middle, Operand.Constant64_0, Operand.Constant64_1, Operand.CreateConstant32(second));
		var transform = new Transform();
		Assert.Equal(fits, Lea64Join.Instance.Match(context, transform));
		if (fits)
		{
			Lea64Join.Instance.Transform(context, transform);
			Assert.Same(left, context.Operand1);
			Assert.Equal((long)first + second, context.Operand4.ConstantSigned64);
		}
	}
}
