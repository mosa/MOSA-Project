// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.ARM64.Transforms.Optimizations.Manual;
using Mosa.Compiler.ARM64.Transforms.Tweak;
using Xunit;
using A64 = Mosa.Compiler.ARM64.ARM64;

namespace Mosa.Compiler.ARM64.xUnit;

public sealed class OptimizationTests
{
	[Theory]
	[InlineData(0)]
	[InlineData(1)]
	[InlineData(2)]
	[InlineData(3)]
	public void SelfMove_RemovesOnlyMatchingPhysicalRegister(int kind)
	{
		var physical = new PhysicalRegisters(false);
		var floating = kind >= 2;
		var wide = kind % 2 != 0;
		var register = floating ? CPURegister.d3 : CPURegister.R3;
		var result = Allocate(physical, floating, wide, register);
		var source = Allocate(physical, floating, wide, register);
		var other = Allocate(physical, floating, wide, floating ? CPURegister.d4 : CPURegister.R4);
		var instruction = kind switch
		{
			0 => A64.Mov32,
			1 => A64.Mov64,
			2 => A64.FMov32,
			_ => A64.FMov64
		};
		BaseTransform transform = kind switch
		{
			0 => Mov32SelfMove.Instance,
			1 => Mov64SelfMove.Instance,
			2 => FMov32SelfMove.Instance,
			_ => FMov64SelfMove.Instance
		};
		var context = CreateContext(instruction, result, source);

		Assert.True(transform.Match(context, null));
		transform.Transform(context, null);
		Assert.True(context.Node.IsEmpty);
		Assert.False(transform.Match(CreateContext(instruction, result, other), null));
	}

	[Fact]
	public void SelfMove_PreservesWidthChangingMove()
	{
		var physical = new PhysicalRegisters(false);
		var wide = physical.Allocate64(CPURegister.R0);
		var narrow = physical.Allocate32(CPURegister.R0);
		var truncate = CreateContext(A64.Mov32, narrow, wide);
		var extend = CreateContext(A64.Mov32, wide, narrow);

		Assert.False(Mov32SelfMove.Instance.Match(truncate, null));
		Assert.False(Mov32SelfMove.Instance.Match(extend, null));
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void AddByZero_PreservesSetFlags(bool wide)
	{
		var registers = new VirtualRegisters(false);
		var result = wide ? registers.Allocate64() : registers.Allocate32();
		var value = wide ? registers.Allocate64() : registers.Allocate32();
		var context = CreateContext(wide ? A64.Add64 : A64.Add32, result, value, wide ? Operand.Constant64_0 : Operand.Constant32_0);
		context.Node.IsSetFlags = true;
		var arithmetic = new Context(context.Node);
		context.AppendInstruction(A64.CSet32, registers.Allocate32());
		BaseTransform transform = wide ? Add64ByZero.Instance : Add32ByZero.Instance;

		Assert.False(transform.Match(arithmetic, null));
		Assert.Same(wide ? A64.Add64 : A64.Add32, arithmetic.Instruction);
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void AddByZero_RewritesEitherCommutativeOperand(bool wide)
	{
		var registers = new VirtualRegisters(false);
		var result = wide ? registers.Allocate64() : registers.Allocate32();
		var value = wide ? registers.Allocate64() : registers.Allocate32();
		var zero = wide ? Operand.Constant64_0 : Operand.Constant32_0;
		BaseTransform transform = wide ? Add64ByZero.Instance : Add32ByZero.Instance;

		foreach (var reverse in new[] { false, true })
		{
			var context = CreateContext(wide ? A64.Add64 : A64.Add32, result, reverse ? zero : value, reverse ? value : zero);
			Assert.True(transform.Match(context, null));
			transform.Transform(context, null);
			Assert.Same(wide ? A64.Mov64 : A64.Mov32, context.Instruction);
			Assert.Same(value, context.Operand1);
		}
	}

	[Fact]
	public void SubByZero_DoesNotRewriteZeroMinusValue()
	{
		var registers = new VirtualRegisters(true);
		var context = CreateContext(A64.Sub32, registers.Allocate32(), Operand.Constant32_0, registers.Allocate32());

		Assert.False(Sub32ByZero.Instance.Match(context, null));
	}

	[Theory]
	[InlineData(0)]
	[InlineData(1)]
	[InlineData(2)]
	[InlineData(3)]
	public void MultiplyAndLogicalIdentities_ProduceExpectedMove(int kind)
	{
		var registers = new VirtualRegisters(true);
		var result = registers.Allocate32();
		var value = registers.Allocate32();
		var instruction = kind switch
		{
			0 => A64.Mul32,
			1 => A64.Mul32,
			2 => A64.And32,
			_ => A64.Orr32
		};
		var constant = kind == 1 ? Operand.Constant32_1 : Operand.Constant32_0;
		var context = CreateContext(instruction, result, value, constant);
		BaseTransform transform = kind switch
		{
			0 => Mul32ByZero.Instance,
			1 => Mul32ByOne.Instance,
			2 => And32ByZero.Instance,
			_ => Or32ByZero.Instance
		};

		Assert.True(transform.Match(context, null));
		transform.Transform(context, null);
		Assert.Same(A64.Mov32, context.Instruction);
		if (kind == 0 || kind == 2)
			Assert.True(context.Operand1.IsConstantZero);
		else
			Assert.Same(value, context.Operand1);
	}

	[Theory]
	[InlineData(0)]
	[InlineData(1)]
	[InlineData(2)]
	public void ShiftByZero_UsesMove(int kind)
	{
		var registers = new VirtualRegisters(false);
		var result = registers.Allocate64();
		var value = registers.Allocate64();
		var instruction = kind switch
		{
			0 => A64.Lsl64,
			1 => A64.Lsr64,
			_ => A64.Asr64
		};
		var context = CreateContext(instruction, result, value, Operand.Constant32_0);
		BaseTransform transform = kind switch
		{
			0 => ShiftLeft64ByZero.Instance,
			1 => ShiftRight64ByZero.Instance,
			_ => ArithShiftRight64ByZero.Instance
		};

		Assert.True(transform.Match(context, null));
		transform.Transform(context, null);
		Assert.Same(A64.Mov64, context.Instruction);
		Assert.Same(value, context.Operand1);
	}

	[Fact]
	public void StackPointerOperands_AreNotRewritten()
	{
		var physical = new PhysicalRegisters(false);
		var stack = physical.Allocate64(CPURegister.SP);
		var value = physical.Allocate64(CPURegister.R0);
		var context = CreateContext(A64.Add64, value, stack, Operand.Constant64_0);

		Assert.False(Add64ByZero.Instance.Match(context, null));
	}

	[Fact]
	public void MoveCoalescing_SkipsIntermediateSameWidthMove()
	{
		var registers = new VirtualRegisters(false);
		var source = registers.Allocate64();
		var intermediate = registers.Allocate64();
		var result = registers.Allocate64();
		var block = new BasicBlocks().CreateBlock();
		var first = new Context(block.AfterFirst);
		first.SetInstruction(A64.Mov64, intermediate, source);
		var second = new Context(first.Node);
		second.AppendInstruction(A64.Mov64, result, intermediate);
		var transform = CreateAllocatedTransform(false);

		Assert.True(Mov64Coalescing.Instance.Match(second, transform));
		Mov64Coalescing.Instance.Transform(second, transform);
		Assert.Same(source, second.Operand1);
	}

	[Fact]
	public void MoveCoalescing_PreservesSharedIntermediate()
	{
		var registers = new VirtualRegisters(false);
		var source = registers.Allocate64();
		var intermediate = registers.Allocate64();
		var result = registers.Allocate64();
		var block = new BasicBlocks().CreateBlock();
		var first = new Context(block.AfterFirst);
		first.SetInstruction(A64.Mov64, intermediate, source);
		var otherUse = new Context(first.Node);
		otherUse.AppendInstruction(A64.Mov64, registers.Allocate64(), intermediate);
		var second = new Context(otherUse.Node);
		second.AppendInstruction(A64.Mov64, result, intermediate);
		var transform = CreateAllocatedTransform(false);

		Assert.False(Mov64Coalescing.Instance.Match(second, transform));
	}

	[Fact]
	public void MoveCoalescing_PreservesWidthChangingChain()
	{
		var registers = new VirtualRegisters(false);
		var source = registers.Allocate64();
		var intermediate = registers.Allocate32();
		var result = registers.Allocate64();
		var block = new BasicBlocks().CreateBlock();
		var first = new Context(block.AfterFirst);
		first.SetInstruction(A64.Mov32, intermediate, source);
		var second = new Context(first.Node);
		second.AppendInstruction(A64.Mov32, result, intermediate);
		var transform = CreateAllocatedTransform(false);

		Assert.False(Mov32Coalescing.Instance.Match(second, transform));
	}

	[Fact]
	public void RedundantMovePair_RemovesRepeatedSameDirectionMove()
	{
		var physical = new PhysicalRegisters(false);
		var r0 = physical.Allocate64(CPURegister.R0);
		var r1 = physical.Allocate64(CPURegister.R1);
		var block = new BasicBlocks().CreateBlock();
		var first = new Context(block.AfterFirst);
		first.SetInstruction(A64.Mov64, r0, r1);
		var second = new Context(first.Node);
		second.AppendInstruction(A64.Mov64, r0, r1);
		var transform = CreateAllocatedTransform(true);

		Assert.True(Mov64RedundantPair.Instance.Match(second, transform));
		Mov64RedundantPair.Instance.Transform(second, transform);
		Assert.True(second.Node.IsNop);
	}

	[Fact]
	public void RedundantMovePair_PreservesOppositeDirectionSwap()
	{
		var physical = new PhysicalRegisters(false);
		var r0 = physical.Allocate64(CPURegister.R0);
		var r1 = physical.Allocate64(CPURegister.R1);
		var block = new BasicBlocks().CreateBlock();
		var first = new Context(block.AfterFirst);
		first.SetInstruction(A64.Mov64, r0, r1);
		var second = new Context(first.Node);
		second.AppendInstruction(A64.Mov64, r1, r0);
		var transform = CreateAllocatedTransform(true);

		Assert.False(Mov64RedundantPair.Instance.Match(second, transform));
		Assert.False(second.Node.IsNop);
	}

	[Fact]
	public void RedundantMovePair_PreservesWidthChangingPair()
	{
		var physical = new PhysicalRegisters(false);
		var wide = physical.Allocate64(CPURegister.R0);
		var narrow = physical.Allocate32(CPURegister.R0);
		var block = new BasicBlocks().CreateBlock();
		var first = new Context(block.AfterFirst);
		first.SetInstruction(A64.Mov32, narrow, wide);
		var second = new Context(first.Node);
		second.AppendInstruction(A64.Mov32, wide, narrow);
		var transform = CreateAllocatedTransform(true);

		Assert.False(Mov32RedundantPair.Instance.Match(second, transform));
	}

	[Fact]
	public void CommutativeOrdering_MovesLowerUseCountOperandFirst()
	{
		var registers = new VirtualRegisters(false);
		var frequent = registers.Allocate64();
		var infrequent = registers.Allocate64();
		var result = registers.Allocate64();
		var block = new BasicBlocks().CreateBlock();
		var use1 = new Context(block.AfterFirst);
		use1.SetInstruction(A64.Mov64, registers.Allocate64(), frequent);
		var use2 = new Context(use1.Node);
		use2.AppendInstruction(A64.Mov64, registers.Allocate64(), frequent);
		var operation = new Context(use2.Node);
		operation.AppendInstruction(A64.Add64, result, frequent, infrequent);
		var transform = CreateAllocatedTransform(false);

		Assert.True(Add64Ordering.Instance.Match(operation, transform));
		Add64Ordering.Instance.Transform(operation, transform);
		Assert.Same(infrequent, operation.Operand1);
		Assert.Same(frequent, operation.Operand2);
	}

	[Fact]
	public void CommutativeOrdering_PreservesResultAlias()
	{
		var registers = new VirtualRegisters(false);
		var frequent = registers.Allocate64();
		var infrequent = registers.Allocate64();
		var block = new BasicBlocks().CreateBlock();
		var use = new Context(block.AfterFirst);
		use.SetInstruction(A64.Mov64, registers.Allocate64(), frequent);
		var operation = new Context(use.Node);
		operation.AppendInstruction(A64.Add64, frequent, frequent, infrequent);
		var transform = CreateAllocatedTransform(false);

		Assert.False(Add64Ordering.Instance.Match(operation, transform));
	}

	[Theory]
	[InlineData(false, false)]
	[InlineData(false, true)]
	[InlineData(true, false)]
	[InlineData(true, true)]
	public void MultiplyConsolidation_UsesOtherOperandAndRemovesSingleUseConstant(bool matchOne, bool immediateMove)
	{
		var registers = new VirtualRegisters(false);
		var value = registers.Allocate64();
		var constant = registers.Allocate64();
		var result = registers.Allocate64();
		var block = new BasicBlocks().CreateBlock();
		var materialization = new Context(block.AfterFirst);
		var constantMove = immediateMove ? A64.Movw64 : A64.Mov64;
		materialization.SetInstruction(constantMove, constant, matchOne ? Operand.CreateConstant64(1) : Operand.Constant64_0);
		var materializationNode = materialization.Node;
		var operation = new Context(materializationNode);
		operation.AppendInstruction(A64.Mul64, result, value, constant);
		var transform = CreateAllocatedTransform(false);
		BaseTransform consolidation = matchOne ? Mul64Mov64ByOne.Instance : Mul64Mov64ByZero.Instance;

		Assert.True(consolidation.Match(operation, transform));
		consolidation.Transform(operation, transform);
		Assert.Same(A64.Mov64, operation.Instruction);
		if (matchOne)
			Assert.Same(value, operation.Operand1);
		else
			Assert.True(operation.Operand1.IsConstantZero);
		Assert.True(materializationNode.IsEmptyOrNop);
	}

	[Fact]
	public void MultiplyConsolidation_PreservesAliasedConstantResult()
	{
		var registers = new VirtualRegisters(false);
		var value = registers.Allocate64();
		var constant = registers.Allocate64();
		var block = new BasicBlocks().CreateBlock();
		var materialization = new Context(block.AfterFirst);
		materialization.SetInstruction(A64.Movw64, constant, Operand.Constant64_0);
		var operation = new Context(materialization.Node);
		operation.AppendInstruction(A64.Mul64, constant, value, constant);
		var transform = CreateAllocatedTransform(false);

		Assert.False(Mul64Mov64ByZero.Instance.Match(operation, transform));
		Assert.False(materialization.Node.IsNop);
	}

	[Fact]
	public void MultiplyConsolidation_PreservesSharedConstant()
	{
		var registers = new VirtualRegisters(false);
		var value = registers.Allocate64();
		var constant = registers.Allocate64();
		var result = registers.Allocate64();
		var block = new BasicBlocks().CreateBlock();
		var materialization = new Context(block.AfterFirst);
		materialization.SetInstruction(A64.Mov64, constant, Operand.Constant64_0);
		var otherUse = new Context(materialization.Node);
		otherUse.AppendInstruction(A64.Mov64, registers.Allocate64(), constant);
		var operation = new Context(otherUse.Node);
		operation.AppendInstruction(A64.Mul64, result, value, constant);
		var transform = CreateAllocatedTransform(false);

		Assert.False(Mul64Mov64ByZero.Instance.Match(operation, transform));
		Assert.False(materialization.Node.IsNop);
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void AndNotSelection_UsesUninvertedOperandAndRemovesSingleUseNot(bool invertedOnLeft)
	{
		var registers = new VirtualRegisters(false);
		var left = registers.Allocate64();
		var right = registers.Allocate64();
		var inverted = registers.Allocate64();
		var result = registers.Allocate64();
		var block = new BasicBlocks().CreateBlock();
		var not = new Context(block.AfterFirst);
		not.SetInstruction(A64.Mvn64, inverted, right);
		var notNode = not.Node;
		var operation = new Context(notNode);
		operation.AppendInstruction(A64.And64, result,
			invertedOnLeft ? inverted : left,
			invertedOnLeft ? left : inverted);
		var transform = CreateAllocatedTransform(false);

		Assert.True(And64Not64Selection.Instance.Match(operation, transform));
		And64Not64Selection.Instance.Transform(operation, transform);
		Assert.Same(A64.Bic64, operation.Instruction);
		Assert.Same(left, operation.Operand1);
		Assert.Same(right, operation.Operand2);
		Assert.True(notNode.IsEmptyOrNop);
	}

	[Fact]
	public void AndNotSelection_PreservesSharedNotAndAliasedResult()
	{
		var registers = new VirtualRegisters(false);
		var left = registers.Allocate64();
		var right = registers.Allocate64();
		var inverted = registers.Allocate64();
		var result = registers.Allocate64();
		var block = new BasicBlocks().CreateBlock();
		var not = new Context(block.AfterFirst);
		not.SetInstruction(A64.Mvn64, inverted, right);
		var otherUse = new Context(not.Node);
		otherUse.AppendInstruction(A64.Mov64, registers.Allocate64(), inverted);
		var operation = new Context(otherUse.Node);
		operation.AppendInstruction(A64.And64, result, left, inverted);
		var transform = CreateAllocatedTransform(false);

		Assert.True(And64Not64Selection.Instance.Match(operation, transform));
		And64Not64Selection.Instance.Transform(operation, transform);
		Assert.False(not.Node.IsEmptyOrNop);
	}

	[Fact]
	public void AndNotSelection_PreservesAliasedResult()
	{
		var registers = new VirtualRegisters(false);
		var left = registers.Allocate64();
		var right = registers.Allocate64();
		var inverted = registers.Allocate64();
		var block = new BasicBlocks().CreateBlock();
		var not = new Context(block.AfterFirst);
		not.SetInstruction(A64.Mvn64, inverted, right);
		var operation = new Context(not.Node);
		operation.AppendInstruction(A64.And64, left, left, inverted);
		var transform = CreateAllocatedTransform(false);

		Assert.False(And64Not64Selection.Instance.Match(operation, transform));
	}

	[Fact]
	public void AndNotSelection_ChecksImmediateAndStackPointerLegality()
	{
		var registers = new VirtualRegisters(false);
		var left = registers.Allocate64();
		var inverted = registers.Allocate64();
		var result = registers.Allocate64();
		var block = new BasicBlocks().CreateBlock();
		var not = new Context(block.AfterFirst);
		not.SetInstruction(A64.Mvn64, inverted, Operand.CreateConstant64(0));
		var operation = new Context(not.Node);
		operation.AppendInstruction(A64.And64, result, left, inverted);
		var transform = CreateAllocatedTransform(false);

		Assert.False(And64Not64Selection.Instance.Match(operation, transform));

		var physical = new PhysicalRegisters(false);
		var stack = physical.Allocate64(CPURegister.SP);
		var physicalInverted = registers.Allocate64();
		var physicalNot = new Context(block.AfterFirst);
		physicalNot.SetInstruction(A64.Mvn64, physicalInverted, stack);
		var stackOperation = new Context(physicalNot.Node);
		stackOperation.AppendInstruction(A64.And64, result, left, physicalInverted);
		Assert.False(And64Not64Selection.Instance.Match(stackOperation, transform));
	}

	private static Transform CreateAllocatedTransform(bool allocated)
	{
		var transform = new Transform();
		typeof(Transform).GetProperty(nameof(Transform.AreCPURegistersAllocated)).SetValue(transform, allocated);
		return transform;
	}

	private static Operand Allocate(PhysicalRegisters registers, bool floating, bool wide, PhysicalRegister register)
	{
		return floating ? wide ? registers.AllocateR8(register) : registers.AllocateR4(register)
			: wide ? registers.Allocate64(register) : registers.Allocate32(register);
	}

	private static Context CreateContext(BaseInstruction instruction, Operand result, Operand operand1, Operand operand2 = null)
	{
		var context = new Context(new BasicBlocks().CreateBlock().AfterFirst);
		if (operand2 == null)
			context.SetInstruction(instruction, result, operand1);
		else
			context.SetInstruction(instruction, result, operand1, operand2);
		return context;
	}
}
