// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Reflection;
using Mosa.Compiler.Framework;
using Mosa.Compiler.RISCV64.Transforms;
using Mosa.Compiler.RISCV64.Transforms.BaseIR;
using Xunit;
using RV = Mosa.Compiler.RISCV64.RISCV64;
using Register = Mosa.Compiler.RISCV64.CPURegister;

namespace Mosa.Compiler.RISCV64.xUnit;

public sealed class LoweringTests
{
	[Theory]
	[InlineData(ConditionCode.Equal, 5, 5, 1)]
	[InlineData(ConditionCode.Equal, 5, 6, 0)]
	[InlineData(ConditionCode.NotEqual, 5, 6, 1)]
	[InlineData(ConditionCode.NotEqual, 5, 5, 0)]
	[InlineData(ConditionCode.Less, -1, 1, 1)]
	[InlineData(ConditionCode.Less, 1, -1, 0)]
	[InlineData(ConditionCode.UnsignedLess, -1, 1, 0)]
	[InlineData(ConditionCode.UnsignedLess, 1, -1, 1)]
	[InlineData(ConditionCode.Greater, 2, 1, 1)]
	[InlineData(ConditionCode.GreaterOrEqual, 1, 1, 1)]
	[InlineData(ConditionCode.LessOrEqual, 2, 1, 0)]
	[InlineData(ConditionCode.UnsignedGreater, -1, 1, 1)]
	[InlineData(ConditionCode.UnsignedGreaterOrEqual, 1, 1, 1)]
	[InlineData(ConditionCode.UnsignedLessOrEqual, -1, 1, 0)]
	public void CompareTransform_ProducesCorrectBoolean(ConditionCode condition, long left, long right, int expected)
	{
		var blocks = new BasicBlocks();
		var block = blocks.CreateBlock();
		var context = new Context(block.AfterFirst);
		var registers = new VirtualRegisters(false);
		var transform = CreateTransform(registers);
		var result = registers.Allocate32();
		context.SetInstruction(IR.Compare64x64, condition, result,
			Operand.CreateConstant64((ulong)left), Operand.CreateConstant64((ulong)right));
		var lowering = new CompareTransform(IR.Compare64x64, false);
		lowering.Transform(context, transform);

		Assert.Equal((ulong)expected, Evaluate(block, result, registers, left, right));
	}

	[Theory]
	[InlineData(ConditionCode.Equal, false)]
	[InlineData(ConditionCode.NotEqual, false)]
	[InlineData(ConditionCode.UnsignedLess, true)]
	public void Compare32_CanonicalizesBothOperands(ConditionCode condition, bool unsigned)
	{
		var blocks = new BasicBlocks();
		var block = blocks.CreateBlock();
		var target = blocks.CreateBlock();
		var context = new Context(block.AfterFirst);
		var registers = new VirtualRegisters(false);
		var transform = CreateTransform(registers);
		var left = registers.Allocate32();
		context.SetInstruction(IR.Branch32, condition, null, left, Operand.CreateConstant32(-1), target);
		new CompareTransform(IR.Branch32, true, true).Transform(context, transform);

		var nodes = Nodes(block);
		var shift = unsigned ? RV.Srli : RV.Srai;
		Assert.Equal(9, nodes.Count);
		var comparison = nodes.Skip(nodes.Count - 5).ToArray();
		Assert.Same(RV.Slli, comparison[0].Instruction);
		Assert.Same(shift, comparison[1].Instruction);
		Assert.Same(RV.Slli, comparison[2].Instruction);
		Assert.Same(shift, comparison[3].Instruction);
		Assert.Same(condition == ConditionCode.Equal ? RV.Beq : condition == ConditionCode.NotEqual ? RV.Bne : RV.Bltu, comparison[4].Instruction);
		Assert.Same(comparison[1].Result, comparison[4].Operand1);
		Assert.Same(comparison[3].Result, comparison[4].Operand2);
	}

	[Fact]
	public void BranchTransform_UsesDirectConditionalBranch()
	{
		var blocks = new BasicBlocks();
		var block = blocks.CreateBlock();
		var target = blocks.CreateBlock();
		var context = new Context(block.AfterFirst);
		var registers = new VirtualRegisters(false);
		var transform = CreateTransform(registers);
		var left = registers.Allocate64();
		var right = registers.Allocate64();
		context.SetInstruction(IR.Branch64, ConditionCode.UnsignedLess, null, left, right, target);
		new CompareTransform(IR.Branch64, true).Transform(context, transform);
		Assert.Same(RV.Bltu, context.Instruction);
		Assert.Same(left, context.Operand1);
		Assert.Same(right, context.Operand2);
		Assert.Same(target, context.BranchTarget1);
	}

	[Fact]
	public void FloatingPointCompare_MaterializesConstantBeforeComparison()
	{
		var blocks = new BasicBlocks();
		var block = blocks.CreateBlock();
		var context = new Context(block.AfterFirst);
		var registers = new VirtualRegisters(false);
		var transform = CreateTransform(registers);
		var result = registers.Allocate32();
		var left = registers.AllocateR4();
		var constant = Operand.CreateLabelR4("$c32$40400000");
		context.SetInstruction(IR.CompareR4, ConditionCode.Equal, result, left, constant);
		new FloatingPointCompareTransform(IR.CompareR4, RV.FeqS, RV.FltS, RV.FleS).Transform(context, transform);

		var nodes = Nodes(block);
		Assert.Equal(4, nodes.Count);
		Assert.Same(RV.LoadAddress, nodes[0].Instruction);
		Assert.Same(RV.Lw, nodes[1].Instruction);
		Assert.Same(RV.FmvWX, nodes[2].Instruction);
		Assert.Same(RV.FeqS, nodes[3].Instruction);
		Assert.Same(nodes[0].Result, nodes[1].Operand1);
		Assert.Same(nodes[1].Result, nodes[2].Operand1);
		Assert.Same(nodes[2].Result, nodes[3].Operand2);
	}

	[Fact]
	public void FloatingPointMove_MaterializesConstantWithoutLeavingOriginalInstruction()
	{
		var blocks = new BasicBlocks();
		var block = blocks.CreateBlock();
		var context = new Context(block.AfterFirst);
		var registers = new VirtualRegisters(false);
		var transform = CreateTransform(registers);
		var result = registers.AllocateR4();
		var constant = Operand.CreateLabelR4("$c32$41100000");
		context.SetInstruction(IR.MoveR4, result, constant);
		new FloatingPointMoveTransform(IR.MoveR4).Transform(context, transform);

		var nodes = Nodes(block);
		Assert.Equal(3, nodes.Count);
		Assert.Same(RV.LoadAddress, nodes[0].Instruction);
		Assert.Same(RV.Lw, nodes[1].Instruction);
		Assert.Same(RV.FmvWX, nodes[2].Instruction);
		Assert.Same(result, nodes[2].Result);
		Assert.Same(nodes[1].Result, nodes[2].Operand1);
	}

	[Fact]
	public void BinaryTransform_MaterializesLargeConstantsBeforeAllocation()
	{
		var blocks = new BasicBlocks();
		var block = blocks.CreateBlock();
		var context = new Context(block.AfterFirst);
		var registers = new VirtualRegisters(false);
		var transform = CreateTransform(registers);
		var result = registers.Allocate64();
		var left = registers.Allocate64();
		context.SetInstruction(IR.Add64, result, left, Operand.CreateConstant64(0x12345678));
		new BinaryTransform(IR.Add64, RV.Add).Transform(context, transform);
		Assert.Same(RV.Add, context.Instruction);
		Assert.True(context.Operand2.IsVirtualRegister);
		Assert.Equal(3, registers.Count);
	}

	[Theory]
	[InlineData(0xFFFFFFFFUL, 2UL, 1UL)]
	[InlineData(0x80000000UL, 2UL, 1UL)]
	[InlineData(0x7FFFFFFFUL, 2UL, 0UL)]
	public void MultiplyHighUnsigned32_ComputesUpperProduct(ulong left, ulong right, ulong expected)
	{
		var product = (UInt128)left * right;
		Assert.Equal(expected, (ulong)(product >> 32));
		AssertMultiplyHigh32(IR.MulHu32, true, left, right, expected);
	}

	[Theory]
	[InlineData(0xFFFFFFFFUL, 2UL, 0xFFFFFFFFFFFFFFFFUL)]
	[InlineData(0x80000000UL, 2UL, 0xFFFFFFFFFFFFFFFFUL)]
	[InlineData(0x7FFFFFFFUL, 2UL, 0UL)]
	public void MultiplyHighSigned32_ComputesUpperProduct(ulong left, ulong right, ulong expected)
	{
		var product = (Int128)(int)left * (int)right;
		Assert.Equal(expected, (ulong)(long)(product >> 32));
		AssertMultiplyHigh32(IR.MulHs32, false, left, right, expected);
	}

	private void AssertMultiplyHigh32(BaseInstruction source, bool unsigned, ulong leftValue, ulong rightValue, ulong expected)
	{
		var blocks = new BasicBlocks();
		var block = blocks.CreateBlock();
		var context = new Context(block.AfterFirst);
		var registers = new VirtualRegisters(false);
		var transform = CreateTransform(registers);
		var result = registers.Allocate32();
		var left = registers.Allocate32();
		var right = registers.Allocate32();
		context.SetInstruction(source, result, left, right);
		new MultiplyHighTransform(source, true, unsigned).Transform(context, transform);
		var values = new Dictionary<Operand, ulong> { [left] = leftValue, [right] = rightValue };
		foreach (var node in Nodes(block))
		{
			var operand1 = values[node.Operand1];
			var operand2 = node.Operand2.IsResolvedConstant ? node.Operand2.ConstantUnsigned64 : values[node.Operand2];
			if (node.Instruction == RV.Slli)
				values[node.Result] = operand1 << (int)operand2;
			else if (node.Instruction == RV.Srli)
				values[node.Result] = operand1 >> (int)operand2;
			else if (node.Instruction == RV.Srai)
				values[node.Result] = (ulong)(unchecked((long)operand1) >> (int)operand2);
			else if (node.Instruction == RV.Mul)
				values[node.Result] = unchecked(operand1 * operand2);
			else if (node.Instruction == RV.Addiw)
				values[node.Result] = (ulong)(long)(int)operand1;
			else
				throw new InvalidOperationException($"Unexpected instruction {node.Instruction}");
		}
		Assert.Equal(expected, values[result]);
	}

	[Fact]
	public void AddTransform_LowersFramePlusStackOffsetToAddi()
	{
		var blocks = new BasicBlocks();
		var block = blocks.CreateBlock();
		var context = new Context(block.AfterFirst);
		var registers = new VirtualRegisters(false);
		var transform = CreateTransform(registers);
		var physical = new PhysicalRegisters(false);
		var frame = physical.Allocate64(Register.S0);
		var stackOffset = new LocalStack(false).AllocateManagedPointer();
		var result = registers.Allocate64();
		context.SetInstruction(IR.Add64, result, frame, stackOffset);
		new BinaryTransform(IR.Add64, RV.Add, allowStackOffset: true).Transform(context, transform);
		var node = Assert.Single(Nodes(block));
		Assert.Same(RV.Addi, node.Instruction);
		Assert.Same(frame, node.Operand1);
		Assert.Same(stackOffset, node.Operand2);
	}

	[Fact]
	public void LoadTransform_PreservesUnresolvedStackOffset()
	{
		var blocks = new BasicBlocks();
		var block = blocks.CreateBlock();
		var context = new Context(block.AfterFirst);
		var registers = new VirtualRegisters(false);
		var transform = CreateTransform(registers);
		var physical = new PhysicalRegisters(false);
		var frame = physical.Allocate64(Register.S0);
		var stackOffset = new LocalStack(false).AllocateManagedPointer();
		var result = registers.AllocateManagedPointer();
		context.SetInstruction(IR.LoadManagedPointer, result, frame, stackOffset);
		BaseRISCV64Transform.TransformLoad(transform, context, RV.Ld);
		var node = Assert.Single(Nodes(block));
		Assert.Same(RV.Ld, node.Instruction);
		Assert.Same(frame, node.Operand1);
		Assert.Same(stackOffset, node.Operand2);
	}

	[Fact]
	public void MoveConstantToRegister_MaterializesUnresolvedLabel()
	{
		var blocks = new BasicBlocks();
		var block = blocks.CreateBlock();
		var context = new Context(block.AfterFirst);
		var registers = new VirtualRegisters(false);
		var transform = CreateTransform(registers);
		var result = registers.Allocate64();
		var source = registers.Allocate64();
		var label = Operand.CreateLabel("target", false);
		context.SetInstruction(IR.Store64, null, source, Operand.Constant64_0, label);
		BaseRISCV64Transform.TransformStore(transform, context, RV.Sd);
		var nodes = Nodes(block);
		Assert.Equal(2, nodes.Count);
		Assert.Same(RV.LoadAddress, nodes[0].Instruction);
		Assert.Same(label, nodes[0].Operand1);
		Assert.Same(RV.Sd, nodes[1].Instruction);
		Assert.Same(nodes[0].Result, nodes[1].Operand3);
	}

	[Fact]
	public void DirectCall_UsesUniformFourByteCallInstruction()
	{
		var blocks = new BasicBlocks();
		var block = blocks.CreateBlock();
		var context = new Context(block.AfterFirst);
		var registers = new VirtualRegisters(false);
		var transform = CreateTransform(registers);
		var target = Operand.CreateLabel("target", false);
		context.SetInstruction(IR.CallDirect, null, target);
		new CallTransform().Transform(context, transform);
		var nodes = Nodes(block);
		Assert.Equal(2, nodes.Count);
		Assert.Same(RV.LoadAddress, nodes[0].Instruction);
		Assert.True(nodes[0].Result.IsVirtualRegister);
		Assert.Same(RV.CallRegister, nodes[1].Instruction);
		Assert.Same(nodes[0].Result, nodes[1].Operand1);
	}

	[Fact]
	public void AddressOfLabel_UsesPairedAddressInstruction()
	{
		var blocks = new BasicBlocks();
		var block = blocks.CreateBlock();
		var context = new Context(block.AfterFirst);
		var registers = new VirtualRegisters(false);
		var transform = CreateTransform(registers);
		var result = registers.Allocate64();
		var label = Operand.CreateLabel("target", false);
		context.SetInstruction(IR.AddressOf, result, label);
		var lowering = new AddressOfTransform();
		Assert.True(lowering.Match(context, transform));
		lowering.Transform(context, transform);
		Assert.Same(RV.LoadAddress, context.Instruction);
		Assert.Same(label, context.Operand1);
	}

	[Fact]
	public void UnaryAndPointerTransforms_PreserveWidthsAndOperandOrder()
	{
		var blocks = new BasicBlocks();
		var block = blocks.CreateBlock();
		var context = new Context(block.AfterFirst);
		var registers = new VirtualRegisters(false);
		var transform = CreateTransform(registers);
		var result = registers.Allocate32();
		var operand = registers.Allocate32();
		context.SetInstruction(IR.Not32, result, operand);
		new UnaryTransform(IR.Not32, false, true).Transform(context, transform);
		var nodes = Nodes(block);
		Assert.Equal(2, nodes.Count);
		Assert.Same(RV.Xori, nodes[0].Instruction);
		Assert.Equal(ulong.MaxValue, nodes[0].Operand2.ConstantUnsigned64);
		Assert.Same(RV.Addiw, nodes[1].Instruction);
		Assert.Same(result, nodes[1].Result);

		var pointerBlock = blocks.CreateBlock();
		var pointerContext = new Context(pointerBlock.AfterFirst);
		var pointerResult = registers.Allocate64();
		var pointer = registers.Allocate64();
		var index = registers.Allocate64();
		pointerContext.SetInstruction(IR.SubManagedPointer, pointerResult, pointer, index);
		new BinaryTransform(IR.SubManagedPointer, RV.Sub).Transform(pointerContext, transform);
		var pointerNode = Assert.Single(Nodes(pointerBlock));
		Assert.Same(RV.Sub, pointerNode.Instruction);
		Assert.Same(pointer, pointerNode.Operand1);
		Assert.Same(index, pointerNode.Operand2);
	}

	[Fact]
	public void MixedCompare_UsesOperandWidthIndicatedByIRContract()
	{
		var blocks = new BasicBlocks();
		var block = blocks.CreateBlock();
		var context = new Context(block.AfterFirst);
		var registers = new VirtualRegisters(false);
		var transform = CreateTransform(registers);
		var result64 = registers.Allocate64();
		var left32 = registers.Allocate32();
		var right32 = registers.Allocate32();
		context.SetInstruction(IR.Compare32x64, ConditionCode.UnsignedLess, result64, left32, right32);
		new CompareTransform(IR.Compare32x64, false, true).Transform(context, transform);
		var nodes = Nodes(block);
		Assert.Equal(5, nodes.Count);
		Assert.Same(RV.Sltu, nodes[4].Instruction);
		Assert.Same(result64, nodes[4].Result);

		var otherBlock = blocks.CreateBlock();
		var otherContext = new Context(otherBlock.AfterFirst);
		var result32 = registers.Allocate32();
		var left64 = registers.Allocate64();
		var right64 = registers.Allocate64();
		otherContext.SetInstruction(IR.Compare64x32, ConditionCode.UnsignedLess, result32, left64, right64);
		new CompareTransform(IR.Compare64x32, false).Transform(otherContext, transform);
		var otherNode = Assert.Single(Nodes(otherBlock));
		Assert.Same(RV.Sltu, otherNode.Instruction);
		Assert.Same(left64, otherNode.Operand1);
		Assert.Same(right64, otherNode.Operand2);
	}

	[Fact]
	public void UnsignedDivide32_UsesNativeInstructionAndZeroExtendsResult()
	{
		var blocks = new BasicBlocks();
		var block = blocks.CreateBlock();
		var context = new Context(block.AfterFirst);
		var registers = new VirtualRegisters(false);
		var transform = CreateTransform(registers);
		var result = registers.Allocate32();
		var left = registers.Allocate32();
		var right = registers.Allocate32();
		context.SetInstruction(IR.DivUnsigned32, result, left, right);
		new DivideTransform(IR.DivUnsigned32, RV.Divuw, true, true).Transform(context, transform);

		var nodes = Nodes(block);
		Assert.Equal(3, nodes.Count);
		Assert.Same(RV.Divuw, nodes[0].Instruction);
		Assert.Same(RV.Slli, nodes[1].Instruction);
		Assert.Same(RV.Srli, nodes[2].Instruction);
		Assert.Equal(32UL, nodes[1].Operand2.ConstantUnsigned64);
		Assert.Equal(32UL, nodes[2].Operand2.ConstantUnsigned64);
		Assert.NotSame(result, nodes[0].Result);
		Assert.Same(result, nodes[2].Result);
	}

	[Fact]
	public void UnsignedDivide64_UsesSingleNativeInstruction()
	{
		var blocks = new BasicBlocks();
		var block = blocks.CreateBlock();
		var context = new Context(block.AfterFirst);
		var registers = new VirtualRegisters(false);
		var transform = CreateTransform(registers);
		var result = registers.Allocate64();
		var left = registers.Allocate64();
		var right = registers.Allocate64();
		context.SetInstruction(IR.DivUnsigned64, result, left, right);
		new DivideTransform(IR.DivUnsigned64, RV.Divu, false).Transform(context, transform);

		var node = Assert.Single(Nodes(block));
		Assert.Same(RV.Divu, node.Instruction);
		Assert.Same(result, node.Result);
	}

	[Fact]
	public void Unsigned32Comparison_ZeroExtendsBeforeCompare()
	{
		var blocks = new BasicBlocks();
		var block = blocks.CreateBlock();
		var context = new Context(block.AfterFirst);
		var registers = new VirtualRegisters(false);
		var transform = CreateTransform(registers);
		var result = registers.Allocate32();
		var left = registers.Allocate32();
		var right = registers.Allocate32();
		context.SetInstruction(IR.Compare32x32, ConditionCode.UnsignedLess, result, left, right);
		new CompareTransform(IR.Compare32x32, false, true).Transform(context, transform);

		var nodes = Nodes(block);
		Assert.Equal(5, nodes.Count);
		Assert.Same(RV.Slli, nodes[0].Instruction);
		Assert.Same(RV.Srli, nodes[1].Instruction);
		Assert.Same(RV.Slli, nodes[2].Instruction);
		Assert.Same(RV.Srli, nodes[3].Instruction);
		Assert.Same(RV.Sltu, nodes[4].Instruction);
	}

	[Theory]
	[InlineData(5UL, 7UL, 0UL, 12UL)]
	[InlineData(5UL, 7UL, 1UL, 13UL)]
	[InlineData(0xFFFFFFFFFFFFFFFFUL, 0UL, 1UL, 0UL)]
	public void AddCarryIn64_UsesRawThirdOperand(ulong left, ulong right, ulong carry, ulong expected)
	{
		AssertCarryIn(IR.AddCarryIn64, false, left, right, carry, expected);
	}

	[Theory]
	[InlineData(5UL, 7UL, 0UL, 0xFFFFFFFFFFFFFFFEUL)]
	[InlineData(5UL, 7UL, 1UL, 0xFFFFFFFFFFFFFFFDUL)]
	[InlineData(0UL, 0UL, 1UL, 0xFFFFFFFFFFFFFFFFUL)]
	public void SubCarryIn64_UsesRawThirdOperand(ulong left, ulong right, ulong carry, ulong expected)
	{
		AssertCarryIn(IR.SubCarryIn64, true, left, right, carry, expected);
	}

	private void AssertCarryIn(BaseInstruction source, bool subtract, ulong leftValue, ulong rightValue, ulong carryValue, ulong expected)
	{
		var blocks = new BasicBlocks();
		var block = blocks.CreateBlock();
		var context = new Context(block.AfterFirst);
		var registers = new VirtualRegisters(false);
		var transform = CreateTransform(registers);
		var result = registers.Allocate64();
		var left = registers.Allocate64();
		var right = registers.Allocate64();
		var carry = registers.Allocate64();
		context.SetInstruction(source, result, left, right, carry);
		new CarryInTransform(source, subtract, false).Transform(context, transform);
		var nodes = Nodes(block);
		Assert.Equal(2, nodes.Count);
		var first = subtract ? unchecked(leftValue - rightValue) : unchecked(leftValue + rightValue);
		var actual = subtract ? unchecked(first - carryValue) : unchecked(first + carryValue);
		Assert.Equal(expected, actual);
		Assert.Same(subtract ? RV.Sub : RV.Add, nodes[0].Instruction);
		Assert.Same(subtract ? RV.Sub : RV.Add, nodes[1].Instruction);
		Assert.Same(carry, nodes[1].Operand2);
		Assert.Same(result, nodes[1].Result);
	}

	[Theory]
	[InlineData(0xFFFFFFFFFFFFFFFFUL, 1UL, 0UL, 1UL)]
	[InlineData(0xFFFFFFFFFFFFFFFEUL, 1UL, 0xFFFFFFFFFFFFFFFFUL, 0UL)]
	[InlineData(0UL, 0UL, 0UL, 0UL)]
	public void AddCarry64_ComputesResultAndCarry(ulong left, ulong right, ulong expectedResult, ulong expectedCarry)
	{
		AssertCarry(IR.AddCarryOut64, false, false, left, right, expectedResult, expectedCarry);
	}

	[Theory]
	[InlineData(0UL, 1UL, 0xFFFFFFFFFFFFFFFFUL, 1UL)]
	[InlineData(1UL, 1UL, 0UL, 0UL)]
	[InlineData(0x8000000000000000UL, 1UL, 0x7FFFFFFFFFFFFFFFUL, 0UL)]
	public void SubCarry64_ComputesResultAndBorrow(ulong left, ulong right, ulong expectedResult, ulong expectedCarry)
	{
		AssertCarry(IR.SubCarryOut64, true, false, left, right, expectedResult, expectedCarry);
	}

	[Fact]
	public void AddCarry32_ZeroExtendsBeforeUnsignedComparison()
	{
		var blocks = new BasicBlocks();
		var block = blocks.CreateBlock();
		var context = new Context(block.AfterFirst);
		var registers = new VirtualRegisters(false);
		var transform = CreateTransform(registers);
		var result = registers.Allocate32();
		var flag = registers.Allocate32();
		var left = registers.Allocate32();
		var right = registers.Allocate32();
		context.SetInstruction2(IR.AddCarryOut32, result, flag, left, right);
		new CarryTransform(IR.AddCarryOut32, false, true).Transform(context, transform);

		var nodes = Nodes(block);
		Assert.Same(RV.Addw, nodes[0].Instruction);
		Assert.Equal(8, nodes.Count);
		Assert.Same(RV.Sltu, nodes[7].Instruction);
		Assert.Same(flag, nodes[7].Result);
		Assert.Null(context.Result2);
	}

	[Theory]
	[InlineData(0x7FFFFFFFFFFFFFFFUL, 1UL, 0x8000000000000000UL, 1UL)]
	[InlineData(0x8000000000000000UL, 0xFFFFFFFFFFFFFFFFUL, 0x7FFFFFFFFFFFFFFFUL, 1UL)]
	[InlineData(0x7FFFFFFFFFFFFFFFUL, 0UL, 0x7FFFFFFFFFFFFFFFUL, 0UL)]
	[InlineData(0xFFFFFFFFFFFFFFFFUL, 1UL, 0UL, 0UL)]
	public void AddOverflow64_ComputesSignedOverflow(ulong left, ulong right, ulong expectedResult, ulong expectedOverflow)
	{
		AssertOverflow(IR.AddOverflowOut64, false, left, right, expectedResult, expectedOverflow);
	}

	[Theory]
	[InlineData(0x8000000000000000UL, 1UL, 0x7FFFFFFFFFFFFFFFUL, 1UL)]
	[InlineData(0x7FFFFFFFFFFFFFFFUL, 0xFFFFFFFFFFFFFFFFUL, 0x8000000000000000UL, 1UL)]
	[InlineData(0UL, 1UL, 0xFFFFFFFFFFFFFFFFUL, 0UL)]
	[InlineData(0x8000000000000000UL, 0UL, 0x8000000000000000UL, 0UL)]
	public void SubOverflow64_ComputesSignedOverflow(ulong left, ulong right, ulong expectedResult, ulong expectedOverflow)
	{
		AssertOverflow(IR.SubOverflowOut64, true, left, right, expectedResult, expectedOverflow);
	}

	private void AssertOverflow(BaseInstruction source, bool subtract, ulong leftValue, ulong rightValue, ulong expectedResult, ulong expectedOverflow)
	{
		var blocks = new BasicBlocks();
		var block = blocks.CreateBlock();
		var context = new Context(block.AfterFirst);
		var registers = new VirtualRegisters(false);
		var transform = CreateTransform(registers);
		var result = registers.Allocate64();
		var flag = registers.Allocate64();
		var left = registers.Allocate64();
		var right = registers.Allocate64();
		context.SetInstruction2(source, result, flag, left, right);
		new OverflowTransform(source, subtract, false).Transform(context, transform);
		var values = new Dictionary<Operand, ulong> { [left] = leftValue, [right] = rightValue };
		foreach (var node in Nodes(block))
		{
			var operand1 = node.Operand1.Register == Register.Zero ? 0 : values[node.Operand1];
			var operand2 = node.Operand2.Register == Register.Zero ? 0 : values[node.Operand2];
			if (node.Instruction == RV.Add)
				values[node.Result] = unchecked(operand1 + operand2);
			else if (node.Instruction == RV.Sub)
				values[node.Result] = unchecked(operand1 - operand2);
			else if (node.Instruction == RV.Xor)
				values[node.Result] = operand1 ^ operand2;
			else if (node.Instruction == RV.And)
				values[node.Result] = operand1 & operand2;
			else if (node.Instruction == RV.Slt)
				values[node.Result] = unchecked((long)operand1) < unchecked((long)operand2) ? 1UL : 0UL;
			else
				throw new InvalidOperationException($"Unexpected instruction {node.Instruction}");
		}
		Assert.Equal(expectedResult, values[result]);
		Assert.Equal(expectedOverflow, values[flag]);
	}

	private void AssertCarry(BaseInstruction source, bool subtract, bool is32Bit, ulong leftValue, ulong rightValue, ulong expectedResult, ulong expectedCarry)
	{
		var blocks = new BasicBlocks();
		var block = blocks.CreateBlock();
		var context = new Context(block.AfterFirst);
		var registers = new VirtualRegisters(false);
		var transform = CreateTransform(registers);
		var result = registers.Allocate64();
		var flag = registers.Allocate64();
		var left = registers.Allocate64();
		var right = registers.Allocate64();
		context.SetInstruction2(source, result, flag, left, right);
		new CarryTransform(source, subtract, is32Bit).Transform(context, transform);
		var values = new Dictionary<Operand, ulong> { [left] = leftValue, [right] = rightValue };
		foreach (var node in Nodes(block))
		{
			var operand1 = values[node.Operand1];
			var operand2 = values[node.Operand2];
			if (node.Instruction == RV.Add)
				values[node.Result] = unchecked(operand1 + operand2);
			else if (node.Instruction == RV.Sub)
				values[node.Result] = unchecked(operand1 - operand2);
			else if (node.Instruction == RV.Sltu)
				values[node.Result] = operand1 < operand2 ? 1UL : 0UL;
			else
				throw new InvalidOperationException($"Unexpected instruction {node.Instruction}");
		}
		Assert.Equal(expectedResult, values[result]);
		Assert.Equal(expectedCarry, values[flag]);
	}

	private static Transform CreateTransform(VirtualRegisters registers)
	{
		var transform = new Transform();
		typeof(Transform).GetProperty(nameof(Transform.VirtualRegisters)).SetValue(transform, registers);
		typeof(Transform).GetProperty(nameof(Transform.PhysicalRegisters)).SetValue(transform, new PhysicalRegisters(false));
		return transform;
	}

	private static ulong Evaluate(BasicBlock block, Operand result, VirtualRegisters registers, long left, long right)
	{
		var values = new Dictionary<Operand, ulong>();
		foreach (var node in Nodes(block))
		{
			var operand1 = Value(node.Operand1);
			var operand2 = Value(node.Operand2);
			if (node.Instruction == RV.Addi)
				values[node.Result] = unchecked(operand1 + (ulong)node.Operand2.ConstantSigned64);
			else if (node.Instruction == RV.Slli)
				values[node.Result] = operand1 << (int)node.Operand2.ConstantUnsigned64;
			else if (node.Instruction == RV.Lui)
				values[node.Result] = unchecked((ulong)(int)(node.Operand1.ConstantUnsigned64 << 12));
			else if (node.Instruction == RV.Xor)
				values[node.Result] = operand1 ^ operand2;
			else if (node.Instruction == RV.Sltu)
				values[node.Result] = operand1 < operand2 ? 1UL : 0UL;
			else if (node.Instruction == RV.Slt)
				values[node.Result] = unchecked((long)operand1) < unchecked((long)operand2) ? 1UL : 0UL;
			else if (node.Instruction == RV.Xori)
				values[node.Result] = operand1 ^ node.Operand2.ConstantUnsigned64;
			else
				throw new InvalidOperationException($"Unexpected instruction {node.Instruction}");
		}
		return values[result];

		ulong Value(Operand operand)
		{
			if (operand.Register == Register.Zero)
				return 0;
			if (operand.IsResolvedConstant)
				return operand.ConstantUnsigned64;
			if (values.TryGetValue(operand, out var value))
				return value;
			throw new InvalidOperationException($"No value for {operand}");
		}
	}

	private static List<Node> Nodes(BasicBlock block)
	{
		var nodes = new List<Node>();
		for (var node = block.First.Next; !node.IsBlockEndInstruction; node = node.Next)
			if (!node.IsEmptyOrNop)
				nodes.Add(node);
		return nodes;
	}
}
