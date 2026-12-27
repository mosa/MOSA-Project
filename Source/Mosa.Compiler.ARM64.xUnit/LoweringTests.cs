// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Reflection;
using System.Runtime.CompilerServices;
using Mosa.Compiler.ARM64.Transforms.BaseIR;
using Mosa.Compiler.Common.Exceptions;
using Xunit;
using A64 = Mosa.Compiler.ARM64.ARM64;

namespace Mosa.Compiler.ARM64.xUnit;

public sealed class LoweringTests
{
	[Theory]
	[InlineData(0, false)]
	[InlineData(0, true)]
	[InlineData(1, false)]
	[InlineData(1, true)]
	[InlineData(2, false)]
	[InlineData(2, true)]
	[InlineData(3, false)]
	[InlineData(3, true)]
	public void FloatingArithmetic_UsesMatchingInstruction(int operation, bool wide)
	{
		var transform = CreateTransform(out var registers, out _, out _);
		var result = wide ? registers.AllocateR8() : registers.AllocateR4();
		var left = wide ? registers.AllocateR8() : registers.AllocateR4();
		var right = wide ? registers.AllocateR8() : registers.AllocateR4();
		var lowering = (operation, wide) switch
		{
			(0, false) => (IR.AddR4, A64.FAdd32, (FloatingPointBinary)AddR4.Instance),
			(0, true) => (IR.AddR8, A64.FAdd64, AddR8.Instance),
			(1, false) => (IR.SubR4, A64.FSub32, SubR4.Instance),
			(1, true) => (IR.SubR8, A64.FSub64, SubR8.Instance),
			(2, false) => (IR.MulR4, A64.FMul32, MulR4.Instance),
			(2, true) => (IR.MulR8, A64.FMul64, MulR8.Instance),
			(3, false) => (IR.DivR4, A64.FDiv32, DivR4.Instance),
			_ => (IR.DivR8, A64.FDiv64, DivR8.Instance)
		};
		var context = CreateContext(lowering.Item1, result, left, right);

		lowering.Item3.Transform(context, transform);

		Assert.Same(lowering.Item2, context.Instruction);
		Assert.Same(result, context.Result);
		Assert.Same(left, context.Operand1);
		Assert.Same(right, context.Operand2);
		Assert.Contains(lowering.Item3, IRTransforms.List);
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void FloatingPrecisionConversion_UsesMatchingInstruction(bool widen)
	{
		var transform = CreateTransform(out var registers, out _, out _);
		var result = widen ? registers.AllocateR8() : registers.AllocateR4();
		var source = widen ? registers.AllocateR4() : registers.AllocateR8();
		var context = CreateContext(widen ? IR.ConvertR4ToR8 : IR.ConvertR8ToR4, result, source);
		BaseIRTransform lowering = widen ? ConvertR4ToR8.Instance : ConvertR8ToR4.Instance;

		lowering.Transform(context, transform);

		Assert.Same(widen ? A64.FCvt32To64 : A64.FCvt64To32, context.Instruction);
		Assert.Same(result, context.Result);
		Assert.Same(source, context.Operand1);
		Assert.Contains(lowering, IRTransforms.List);
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void SignedIntegerConversion_UsesMatchingInstruction(bool wide)
	{
		var transform = CreateTransform(out var registers, out _, out _);
		var result = wide ? registers.AllocateR8() : registers.AllocateR4();
		var source = registers.Allocate32();
		var context = CreateContext(wide ? IR.ConvertI32ToR8 : IR.ConvertI32ToR4, result, source);
		BaseIRTransform lowering = wide ? ConvertI32ToR8.Instance : ConvertI32ToR4.Instance;

		lowering.Transform(context, transform);

		Assert.Same(wide ? A64.SCvtF32To64 : A64.SCvtF32To32, context.Instruction);
		Assert.Same(result, context.Result);
		Assert.Same(source, context.Operand1);
		Assert.Contains(lowering, IRTransforms.List);
	}

	[Theory]
	[InlineData(0)]
	[InlineData(1)]
	[InlineData(2)]
	public void IntegerToSingleConversion_UsesMatchingInstruction(int kind)
	{
		var transform = CreateTransform(out var registers, out _, out _);
		var result = registers.AllocateR4();
		var source = kind == 1 ? registers.Allocate32() : registers.Allocate64();
		var ir = kind switch
		{
			0 => IR.ConvertI64ToR4,
			1 => IR.ConvertU32ToR4,
			_ => IR.ConvertU64ToR4
		};
		var expected = kind switch
		{
			0 => A64.SCvtF64To32,
			1 => A64.UCvtF32To32,
			_ => A64.UCvtF64To32
		};
		BaseIRTransform lowering = kind switch
		{
			0 => ConvertI64ToR4.Instance,
			1 => ConvertU32ToR4.Instance,
			_ => ConvertU64ToR4.Instance
		};
		var context = CreateContext(ir, result, source);

		lowering.Transform(context, transform);

		Assert.Same(expected, context.Instruction);
		Assert.Same(result, context.Result);
		Assert.Same(source, context.Operand1);
		Assert.Contains(lowering, IRTransforms.List);
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void FloatToSignedInteger_UsesMatchingInstruction(bool wide)
	{
		var transform = CreateTransform(out var registers, out _, out _);
		var result = registers.Allocate32();
		var source = wide ? registers.AllocateR8() : registers.AllocateR4();
		var context = CreateContext(wide ? IR.ConvertR8ToI32 : IR.ConvertR4ToI32, result, source);
		BaseIRTransform lowering = wide ? ConvertR8ToI32.Instance : ConvertR4ToI32.Instance;

		lowering.Transform(context, transform);

		Assert.Same(wide ? A64.FCvtZS64To32 : A64.FCvtZS32To32, context.Instruction);
		Assert.Same(result, context.Result);
		Assert.Same(source, context.Operand1);
		Assert.Contains(lowering, IRTransforms.List);
	}

	[Theory]
	[InlineData(0)]
	[InlineData(1)]
	[InlineData(2)]
	[InlineData(3)]
	[InlineData(4)]
	[InlineData(5)]
	public void FloatToInteger_UsesMatchingWidthAndSignedness(int kind)
	{
		var transform = CreateTransform(out var registers, out _, out _);
		var wideResult = kind < 2 || kind >= 4;
		var wideSource = (kind & 1) != 0;
		var result = wideResult ? registers.Allocate64() : registers.Allocate32();
		var source = wideSource ? registers.AllocateR8() : registers.AllocateR4();
		var lowering = kind switch
		{
			0 => (IR.ConvertR4ToI64, A64.FCvtZS32To64, (FloatingToInteger)ConvertR4ToI64.Instance),
			1 => (IR.ConvertR8ToI64, A64.FCvtZS64To64, ConvertR8ToI64.Instance),
			2 => (IR.ConvertR4ToU32, A64.FCvtZU32To32, ConvertR4ToU32.Instance),
			3 => (IR.ConvertR8ToU32, A64.FCvtZU64To32, ConvertR8ToU32.Instance),
			4 => (IR.ConvertR4ToU64, A64.FCvtZU32To64, ConvertR4ToU64.Instance),
			_ => (IR.ConvertR8ToU64, A64.FCvtZU64To64, ConvertR8ToU64.Instance)
		};
		var context = CreateContext(lowering.Item1, result, source);

		lowering.Item3.Transform(context, transform);

		Assert.Same(lowering.Item2, context.Instruction);
		Assert.Same(result, context.Result);
		Assert.Same(source, context.Operand1);
		Assert.Contains(lowering.Item3, IRTransforms.List);
	}

	[Theory]
	[InlineData(0, false)]
	[InlineData(0, true)]
	[InlineData(1, false)]
	[InlineData(1, true)]
	[InlineData(2, false)]
	[InlineData(2, true)]
	[InlineData(3, false)]
	[InlineData(3, true)]
	public void ArithmeticFlag_UsesFlagSettingOperationAndCorrectCondition(int kind, bool wide)
	{
		var transform = CreateTransform(out var registers, out _, out _);
		var result = wide ? registers.Allocate64() : registers.Allocate32();
		var flag = registers.Allocate32();
		var left = wide ? registers.Allocate64() : registers.Allocate32();
		var right = wide ? registers.Allocate64() : registers.Allocate32();
		var lowering = (kind, wide) switch
		{
			(0, false) => (IR.AddCarryOut32, A64.Add32, (ArithmeticFlags)AddCarryOut32.Instance, ConditionCode.Carry),
			(0, true) => (IR.AddCarryOut64, A64.Add64, AddCarryOut64.Instance, ConditionCode.Carry),
			(1, false) => (IR.AddOverflowOut32, A64.Add32, AddOverflowOut32.Instance, ConditionCode.Overflow),
			(1, true) => (IR.AddOverflowOut64, A64.Add64, AddOverflowOut64.Instance, ConditionCode.Overflow),
			(2, false) => (IR.SubCarryOut32, A64.Sub32, SubCarryOut32.Instance, ConditionCode.NoCarry),
			(2, true) => (IR.SubCarryOut64, A64.Sub64, SubCarryOut64.Instance, ConditionCode.NoCarry),
			(3, false) => (IR.SubOverflowOut32, A64.Sub32, SubOverflowOut32.Instance, ConditionCode.Overflow),
			_ => (IR.SubOverflowOut64, A64.Sub64, SubOverflowOut64.Instance, ConditionCode.Overflow)
		};
		var blocks = new BasicBlocks();
		var context = new Context(blocks.CreateBlock().AfterFirst);
		context.SetInstruction2(lowering.Item1, result, flag, left, right);

		lowering.Item3.Transform(context, transform);

		Assert.Same(lowering.Item2, context.Node.Previous.Instruction);
		Assert.True(context.Node.Previous.IsSetFlags);
		Assert.Same(result, context.Node.Previous.Result);
		Assert.Same(A64.CSet32, context.Instruction);
		Assert.Equal(lowering.Item4, context.ConditionCode);
		Assert.Same(flag, context.Result);
		Assert.Contains(lowering.Item3, IRTransforms.List);
	}

	[Theory]
	[InlineData(false, false)]
	[InlineData(false, true)]
	[InlineData(true, false)]
	[InlineData(true, true)]
	public void MultiplyFlag_EmitsLowProductAndComparesExtendedResult(bool wide, bool signed)
	{
		var transform = CreateTransform(out var registers, out _, out _);
		var result = wide ? registers.Allocate64() : registers.Allocate32();
		var flag = registers.Allocate32();
		var left = wide ? registers.Allocate64() : registers.Allocate32();
		var right = wide ? registers.Allocate64() : registers.Allocate32();
		var lowering = (wide, signed) switch
		{
			(false, false) => (IR.MulCarryOut32, (MultiplyFlags)MulCarryOut32.Instance, A64.Umull32),
			(false, true) => (IR.MulOverflowOut32, MulOverflowOut32.Instance, A64.Smull32),
			(true, false) => (IR.MulCarryOut64, MulCarryOut64.Instance, A64.Umulh),
			_ => (IR.MulOverflowOut64, MulOverflowOut64.Instance, A64.Smulh)
		};
		var context = new Context(new BasicBlocks().CreateBlock().AfterFirst);
		context.SetInstruction2(lowering.Item1, result, flag, left, right);
		var first = context.Node;

		lowering.Item2.Transform(context, transform);

		Assert.Same(lowering.Item3, first.Instruction);
		Assert.Same(left, first.Operand1);
		Assert.Same(right, first.Operand2);
		Assert.Same(wide ? A64.Mul64 : A64.Mov32, first.Next.Instruction);
		Assert.Same(result, first.Next.Result);
		Assert.Same(A64.Cmp64, context.Node.Previous.Instruction);
		Assert.Same(A64.CSet32, context.Instruction);
		Assert.Equal(ConditionCode.NotEqual, context.ConditionCode);
		Assert.Same(flag, context.Result);
		Assert.Contains(lowering.Item2, IRTransforms.List);
	}

	[Theory]
	[InlineData(ConditionCode.Equal, ConditionCode.Equal)]
	[InlineData(ConditionCode.NotEqual, ConditionCode.NotEqual)]
	[InlineData(ConditionCode.Less, ConditionCode.Signed)]
	[InlineData(ConditionCode.LessOrEqual, ConditionCode.UnsignedLessOrEqual)]
	[InlineData(ConditionCode.UnsignedLess, ConditionCode.Less)]
	[InlineData(ConditionCode.UnsignedLessOrEqual, ConditionCode.LessOrEqual)]
	[InlineData(ConditionCode.Greater, ConditionCode.Greater)]
	[InlineData(ConditionCode.GreaterOrEqual, ConditionCode.GreaterOrEqual)]
	[InlineData(ConditionCode.UnsignedGreater, ConditionCode.UnsignedGreater)]
	[InlineData(ConditionCode.UnsignedGreaterOrEqual, ConditionCode.UnsignedGreaterOrEqual)]
	public void FloatingComparison_MapsArmConditions(ConditionCode input, ConditionCode expected)
	{
		foreach (var wide in new[] { false, true })
		{
			var transform = CreateTransform(out var registers, out _, out _);
			var result = registers.Allocate32();
			var left = wide ? registers.AllocateR8() : registers.AllocateR4();
			var right = wide ? registers.AllocateR8() : registers.AllocateR4();
			var context = CreateContext(wide ? IR.CompareR8 : IR.CompareR4, result, left, right);
			context.ConditionCode = input;
			FloatingPointCompare lowering = wide ? CompareR8.Instance : CompareR4.Instance;

			lowering.Transform(context, transform);

			Assert.Same(wide ? A64.FCmp64 : A64.FCmp32, context.Node.Previous.Instruction);
			Assert.Same(left, context.Node.Previous.Operand1);
			Assert.Same(right, context.Node.Previous.Operand2);
			Assert.Same(A64.CSet32, context.Instruction);
			Assert.Equal(expected, context.ConditionCode);
			Assert.Same(result, context.Result);
			Assert.Contains(lowering, IRTransforms.List);
		}
	}

	[Theory]
	[InlineData(ConditionCode.Equal, 2)]
	[InlineData(ConditionCode.NotEqual, 13)]
	[InlineData(ConditionCode.Less, 1)]
	[InlineData(ConditionCode.LessOrEqual, 3)]
	[InlineData(ConditionCode.Greater, 4)]
	[InlineData(ConditionCode.GreaterOrEqual, 6)]
	[InlineData(ConditionCode.UnsignedLess, 9)]
	[InlineData(ConditionCode.UnsignedLessOrEqual, 11)]
	[InlineData(ConditionCode.UnsignedGreater, 12)]
	[InlineData(ConditionCode.UnsignedGreaterOrEqual, 14)]
	public void FloatingComparison_MatchesOrderedAndUnorderedTruthTable(ConditionCode input, int expectedMask)
	{
		var transform = CreateTransform(out var registers, out _, out _);
		var context = CreateContext(IR.CompareR8, registers.Allocate32(), registers.AllocateR8(), registers.AllocateR8());
		context.ConditionCode = input;

		CompareR8.Instance.Transform(context, transform);

		var armCondition = ARM64Instruction.GetConditionCode(context.ConditionCode);
		var outcomes = new[] { 0b1000, 0b0110, 0b0010, 0b0011 };
		var actualMask = 0;

		for (var index = 0; index < outcomes.Length; index++)
		{
			var flags = outcomes[index];
			var n = (flags & 8) != 0;
			var z = (flags & 4) != 0;
			var c = (flags & 2) != 0;
			var v = (flags & 1) != 0;
			var matches = armCondition switch
			{
				0 => z,
				1 => !z,
				2 => c,
				3 => !c,
				4 => n,
				5 => !n,
				8 => c && !z,
				9 => !c || z,
				10 => n == v,
				11 => n != v,
				12 => !z && n == v,
				13 => z || n != v,
				_ => throw new InvalidOperationException($"Unexpected ARM condition {armCondition}")
			};

			if (matches)
				actualMask |= 1 << index;
		}

		Assert.Equal(expectedMask, actualMask);
	}

	[Theory]
	[InlineData(false, false)]
	[InlineData(false, true)]
	[InlineData(true, false)]
	public void CallStackAdjustment_UsesSpCapableRegisterArithmetic(bool subtract, bool reverse)
	{
		var transform = CreateTransform(out _, out _, out var stack);
		var amount = new PhysicalRegisters(false).Allocate64(CPURegister.R16);
		var context = CreateContext(subtract ? IR.Sub64 : IR.Add64, stack, reverse ? amount : stack, reverse ? stack : amount);

		if (subtract)
			Sub64.Instance.Transform(context, transform);
		else
			Add64.Instance.Transform(context, transform);

		Assert.Same(subtract ? A64.SubExtended64 : A64.AddExtended64, context.Instruction);
		Assert.Same(stack, context.Result);
		Assert.Same(stack, context.Operand1);
		Assert.Equal(subtract ? 0xCB3063FFu : 0x8B3063FFu, FloatingPointEncodingTests.EmitWord(context.Node));
	}

	[Theory]
	[InlineData(false, 0u)]
	[InlineData(true, 0u)]
	[InlineData(false, 4095u)]
	[InlineData(true, 4095u)]
	[InlineData(false, 4096u)]
	[InlineData(true, 4096u)]
	[InlineData(false, 0x12345678u)]
	[InlineData(true, 0x12345678u)]
	public void CallStackAdjustment_MaterializesConstantsBeforeRegisterArithmetic(bool subtract, uint amount)
	{
		var transform = CreateTransform(out _, out _, out var stack);
		var context = CreateContext(subtract ? IR.Sub64 : IR.Add64, stack, stack, Operand.CreateConstant64(amount));

		if (subtract)
			Sub64.Instance.Transform(context, transform);
		else
			Add64.Instance.Transform(context, transform);

		Assert.Same(subtract ? A64.SubExtended64 : A64.AddExtended64, context.Instruction);
		Assert.True(context.Operand2.IsVirtualRegister);
		Assert.Same(context.Operand2, context.Node.Previous.Result);
	}

	[Theory]
	[InlineData(false, 0u, 0x910003FFu)]
	[InlineData(true, 0u, 0xD10003FFu)]
	[InlineData(false, 4095u, 0x913FFFFFu)]
	[InlineData(true, 4095u, 0xD13FFFFFu)]
	[InlineData(false, 4096u, 0x914007FFu)]
	[InlineData(true, 4096u, 0xD14007FFu)]
	public void CallStackAdjustment_ImmediateInstructionEncodesSp(bool subtract, uint amount, uint expected)
	{
		CreateTransform(out _, out _, out var stack);
		var context = CreateContext(subtract ? A64.Sub64 : A64.Add64, stack, stack, Operand.CreateConstant64(amount));

		Assert.Equal(expected, FloatingPointEncodingTests.EmitWord(context.Node));
	}

	[Fact]
	public void SignedWordLoad_UsesSignExtendingInstruction()
	{
		var transform = CreateTransform(out var registers, out _, out _);
		var result = registers.Allocate64();
		var address = registers.Allocate64();
		var context = CreateContext(IR.LoadSignExtend32x64, result, address, Operand.Constant32_0);

		LoadSignExtend32x64.Instance.Transform(context, transform);

		Assert.Same(A64.Ldrsw64, context.Instruction);
		Assert.Same(result, context.Result);
		Assert.Same(address, context.Operand1);
		Assert.Equal(0UL, context.Operand2.ConstantUnsigned64);
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void NegationSubtractsOperandFromZero(bool wide)
	{
		var transform = CreateTransform(out var registers, out _, out _);
		var result = wide ? registers.Allocate64() : registers.Allocate32();
		var operand = wide ? registers.Allocate64() : registers.Allocate32();
		var context = CreateContext(wide ? IR.Neg64 : IR.Neg32, result, operand);

		if (wide)
			Neg64.Instance.Transform(context, transform);
		else
			Neg32.Instance.Transform(context, transform);

		Assert.Same(wide ? A64.Sub64 : A64.Sub32, context.Instruction);
		Assert.Same(result, context.Result);
		Assert.Same(operand, context.Operand2);
		Assert.Same(wide ? A64.Movw64 : A64.Movw32, context.Node.Previous.Instruction);
		Assert.Same(context.Node.Previous.Result, context.Operand1);
		Assert.Equal(0UL, context.Node.Previous.Operand1.ConstantUnsigned64);
	}

	[Theory]
	[InlineData(false, false)]
	[InlineData(false, true)]
	[InlineData(true, false)]
	[InlineData(true, true)]
	public void HalfwordLoad_UsesCorrectExtension(bool signed, bool wideResult)
	{
		var transform = CreateTransform(out var registers, out _, out _);
		var result = wideResult ? registers.Allocate64() : registers.Allocate32();
		var address = registers.Allocate64();
		var context = CreateContext(signed ? IR.LoadSignExtend16x64 : IR.LoadZeroExtend16x64, result, address, Operand.Constant32_0);

		if (signed)
			LoadSignExtend16x64.Instance.Transform(context, transform);
		else
			LoadZeroExtend16x64.Instance.Transform(context, transform);

		Assert.Same(signed ? A64.Ldrsh64 : A64.Ldr16, context.Instruction);
		Assert.Same(result, context.Result);
		Assert.Same(address, context.Operand1);
		Assert.Contains(signed ? LoadSignExtend16x64.Instance : LoadZeroExtend16x64.Instance, IRTransforms.List);
	}

	[Fact]
	public void SignedByteLoad_ExtendsTo64Bits()
	{
		var transform = CreateTransform(out var registers, out _, out _);
		var result = registers.Allocate64();
		var address = registers.Allocate64();
		var context = CreateContext(IR.LoadSignExtend8x64, result, address, Operand.Constant32_0);

		LoadSignExtend8x64.Instance.Transform(context, transform);

		Assert.Same(A64.Ldrsb64, context.Instruction);
		Assert.Same(result, context.Result);
		Assert.Same(address, context.Operand1);
		Assert.Contains(LoadSignExtend8x64.Instance, IRTransforms.List);
	}

	[Fact]
	public void ByteLoad_Preserves32BitResultWidth()
	{
		var transform = CreateTransform(out var registers, out var frame, out _);
		var result = registers.Allocate32();
		var address = registers.Allocate64();
		var context = CreateContext(IR.LoadZeroExtend8x64, result, address, Operand.Constant32_0);

		LoadZeroExtend8x64.Instance.Transform(context, transform);

		Assert.Same(A64.Ldr8, context.Instruction);
		Assert.Same(result, context.Result);
		Assert.True(result.IsInt32);
		Assert.Same(address, context.Operand1);
	}

	[Fact]
	public void Truncate_Uses32BitMoveWith64BitSource()
	{
		var transform = CreateTransform(out var registers, out _, out _);
		var result = registers.Allocate32();
		var source = registers.Allocate64();
		var context = CreateContext(IR.Truncate64x32, result, source);

		Truncate64x32.Instance.Transform(context, transform);

		Assert.Same(A64.Mov32, context.Instruction);
		Assert.Same(result, context.Result);
		Assert.Same(source, context.Operand1);
		Assert.True(source.IsInt64);
	}

	[Fact]
	public void StackAddressAddition_MaterializesUnresolvedLocalBeforeAllocation()
	{
		var transform = CreateTransform(out var registers, out var frame, out _);
		var result = registers.Allocate64();
		var local = new LocalStack(false).Allocate32();
		var context = CreateContext(IR.Add64, result, frame, local);
		var original = context.Node;

		Add64.Instance.Transform(context, transform);

		Assert.Same(A64.AddExtended64, context.Instruction);
		Assert.Same(frame, context.Operand1);
		Assert.True(context.Operand2.IsVirtualRegister);
		Assert.True(context.Operand2.IsInt64);
		var expected = new[] { A64.Movw64, A64.Movt64, A64.Movt64Lsl32, A64.Movt64Lsl48 };
		var materialization = original.Previous;
		for (var index = expected.Length - 1; index >= 0; index--)
		{
			Assert.Same(expected[index], materialization.Instruction);
			Assert.Same(context.Operand2, materialization.Result);
			var offset = materialization.OperandCount == 1 ? materialization.Operand1 : materialization.Operand2;
			Assert.Same(local, offset);
			materialization = materialization.Previous;
		}
	}

	[Fact]
	public void UnresolvedMemoryOffset_UsesNativeWidthAddressTemporary()
	{
		var transform = CreateTransform(out var registers, out var frame, out _);
		var result = registers.Allocate32();
		var local = new LocalStack(false).Allocate32();
		var context = CreateContext(IR.Load32, result, frame, local);
		var original = context.Node;

		Load32.Instance.Transform(context, transform);

		Assert.Same(A64.Ldr32, context.Instruction);
		Assert.Same(frame, context.Operand1);
		Assert.True(context.Operand2.IsVirtualRegister);
		Assert.True(context.Operand2.IsInt64);
		Assert.Same(local, Assert.Single(context.Node.StackSlots));
		var expected = new[] { A64.Movw64, A64.Movt64, A64.Movt64Lsl32, A64.Movt64Lsl48 };
		var materialization = original.Previous;
		for (var index = expected.Length - 1; index >= 0; index--)
		{
			Assert.Same(expected[index], materialization.Instruction);
			Assert.Same(context.Operand2, materialization.Result);
			materialization = materialization.Previous;
		}
	}

	[Theory]
	[InlineData(16)]
	[InlineData(32768)]
	public void AddressOfParameter_MaterializesNativeWidthOffset(int offset)
	{
		var transform = CreateTransform(out var registers, out var frame, out _);
		var result = registers.Allocate64();
		var parameter = new Parameters(false).Allocate(PrimitiveType.Int64, ElementType.I8, "value", offset, 8);
		var context = CreateContext(IR.AddressOf, result, parameter);
		var original = context.Node;

		AddressOf.Instance.Transform(context, transform);

		Assert.Same(A64.AddExtended64, context.Instruction);
		Assert.Same(frame, context.Operand1);
		Assert.True(context.Operand2.IsVirtualRegister);
		Assert.True(context.Operand2.IsInt64);
		Assert.Same(parameter, Assert.Single(context.Node.StackSlots));
		Assert.Same(A64.Movt64Lsl48, original.Previous.Instruction);
	}

	[Theory]
	[InlineData(16)]
	[InlineData(32768)]
	public void StackAddressParameter_MaterializesNativeWidthOffset(int offset)
	{
		var transform = CreateTransform(out var registers, out var frame, out _);
		var result = registers.Allocate64();
		var parameter = new Parameters(false).Allocate(PrimitiveType.Int64, ElementType.I8, "value", offset, 8);
		var context = CreateContext(IR.Add64, result, frame, parameter);
		var original = context.Node;

		Add64.Instance.Transform(context, transform);

		Assert.Same(A64.AddExtended64, context.Instruction);
		Assert.Same(frame, context.Operand1);
		Assert.True(context.Operand2.IsVirtualRegister);
		Assert.True(context.Operand2.IsInt64);
		Assert.Same(parameter, Assert.Single(context.Node.StackSlots));
		Assert.Same(A64.Movt64Lsl48, original.Previous.Instruction);
	}

	[Fact]
	public void SignedAndNarrowParameterForms_UseExpectedMemoryInstructions()
	{
		var transform = CreateTransform(out var registers, out var frame, out _);
		var result = registers.Allocate32();
		var value = registers.Allocate32();
		var parameter = new Parameters(false).Allocate(PrimitiveType.Int32, ElementType.I4, "value", 16, 4);

		var signedByte = CreateContext(IR.LoadParamSignExtend8x32, result, parameter);
		LoadParamSignExtend8x32.Instance.Transform(signedByte, transform);
		Assert.Same(A64.Ldrsb32, signedByte.Instruction);
		Assert.Same(frame, signedByte.Operand1);
		Assert.Same(parameter, signedByte.Operand2);

		var signedHalfword = CreateContext(IR.LoadParamSignExtend16x32, result, parameter);
		LoadParamSignExtend16x32.Instance.Transform(signedHalfword, transform);
		Assert.Same(A64.Ldrsh32, signedHalfword.Instruction);
		Assert.Same(parameter, signedHalfword.Operand2);

		var storeContext = CreateContext(IR.StoreParam8, null, parameter, value);
		StoreParam8.Instance.Transform(storeContext, transform);
		Assert.Same(A64.Str8, storeContext.Instruction);
		Assert.Same(frame, storeContext.Operand1);
		Assert.Same(parameter, storeContext.Operand2);
		Assert.Same(value, storeContext.Operand3);

		storeContext = CreateContext(IR.StoreParam16, null, parameter, value);
		StoreParam16.Instance.Transform(storeContext, transform);
		Assert.Same(A64.Str16, storeContext.Instruction);
		Assert.Same(parameter, storeContext.Operand2);
	}

	[Fact]
	public void LargeNarrowParameterStore_RetainsOriginalParameter()
	{
		var transform = CreateTransform(out var registers, out var frame, out _);
		var value = registers.Allocate32();
		var parameter = new Parameters(false).Allocate(PrimitiveType.Int32, ElementType.I4, "value", 32768, 4);
		var context = CreateContext(IR.StoreParam8, null, parameter, value);

		StoreParam8.Instance.Transform(context, transform);

		Assert.Same(A64.Str8, context.Instruction);
		Assert.Same(frame, context.Operand1);
		Assert.True(context.Operand2.IsVirtualRegister);
		Assert.Same(parameter, Assert.Single(context.Node.StackSlots));
	}

	[Fact]
	public void SignedNarrowExtensions_UseExpectedInstructionsAndEncodings()
	{
		var transform = CreateTransform(out var registers, out _, out _);
		var result = registers.Allocate32();
		var value = registers.Allocate32();
		var byteContext = CreateContext(IR.SignExtend8x32, result, value);
		var halfwordContext = CreateContext(IR.SignExtend16x32, result, value);

		SignExtend8x32.Instance.Transform(byteContext, transform);
		SignExtend16x32.Instance.Transform(halfwordContext, transform);

		Assert.Same(A64.Sxtb32, byteContext.Instruction);
		Assert.Same(A64.Sxth32, halfwordContext.Instruction);
		Assert.Same(value, byteContext.Operand1);
		Assert.Same(value, halfwordContext.Operand1);
		var physical = new PhysicalRegisters(false);
		var w0 = physical.Allocate32(CPURegister.R0);
		var w1 = physical.Allocate32(CPURegister.R1);
		Assert.Equal(0x13001C20u, FloatingPointEncodingTests.EmitWord(new Node(A64.Sxtb32, w0, w1)));
		Assert.Equal(0x13003C20u, FloatingPointEncodingTests.EmitWord(new Node(A64.Sxth32, w0, w1)));
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void FloatingPointMovesAndMemoryOperations_UseExpectedWidth(bool wide)
	{
		var transform = CreateTransform(out var registers, out var frame, out _);
		var value = wide ? registers.AllocateR8() : registers.AllocateR4();
		var result = wide ? registers.AllocateR8() : registers.AllocateR4();
		var address = registers.Allocate64();
		var parameter = new Parameters(false).Allocate(wide ? PrimitiveType.R8 : PrimitiveType.R4,
			wide ? ElementType.R8 : ElementType.R4, "value", 16, wide ? 8u : 4u);
		var move = CreateContext(wide ? IR.MoveR8 : IR.MoveR4, result, value);
		var load = CreateContext(wide ? IR.LoadR8 : IR.LoadR4, result, address, Operand.Constant32_0);
		var parameterLoad = CreateContext(wide ? IR.LoadParamR8 : IR.LoadParamR4, result, parameter);
		var store = new Context(new BasicBlocks().CreateBlock().AfterFirst);
		store.SetInstruction(wide ? IR.StoreR8 : IR.StoreR4, null, address, Operand.Constant32_0, value);
		var parameterStore = CreateContext(wide ? IR.StoreParamR8 : IR.StoreParamR4, null, parameter, value);

		(wide ? (BaseIRTransform)MoveR8.Instance : MoveR4.Instance).Transform(move, transform);
		(wide ? (BaseIRTransform)LoadR8.Instance : LoadR4.Instance).Transform(load, transform);
		(wide ? (BaseIRTransform)LoadParamR8.Instance : LoadParamR4.Instance).Transform(parameterLoad, transform);
		(wide ? (BaseIRTransform)StoreR8.Instance : StoreR4.Instance).Transform(store, transform);
		(wide ? (BaseIRTransform)StoreParamR8.Instance : StoreParamR4.Instance).Transform(parameterStore, transform);

		Assert.Same(wide ? A64.FMov64 : A64.FMov32, move.Instruction);
		Assert.Same(value, move.Operand1);
		Assert.Same(wide ? A64.FLdr64 : A64.FLdr32, load.Instruction);
		Assert.Same(address, load.Operand1);
		Assert.Same(wide ? A64.FLdr64 : A64.FLdr32, parameterLoad.Instruction);
		Assert.Same(frame, parameterLoad.Operand1);
		Assert.Same(parameter, parameterLoad.Operand2);
		Assert.Same(wide ? A64.FStr64 : A64.FStr32, store.Instruction);
		Assert.Same(address, store.Operand1);
		Assert.Same(value, store.Operand3);
		Assert.Same(wide ? A64.FStr64 : A64.FStr32, parameterStore.Instruction);
		Assert.Same(frame, parameterStore.Operand1);
		Assert.Same(parameter, parameterStore.Operand2);
		Assert.Same(value, parameterStore.Operand3);
	}

	[Fact]
	public void ByteZeroExtensions_UseExpectedInstructionsAndEncodings()
	{
		var transform = CreateTransform(out var registers, out _, out _);
		var value = registers.Allocate32();
		var narrow = CreateContext(IR.ZeroExtend8x32, registers.Allocate32(), value);
		var wide = CreateContext(IR.ZeroExtend8x64, registers.Allocate64(), value);

		ZeroExtend8x32.Instance.Transform(narrow, transform);
		ZeroExtend8x64.Instance.Transform(wide, transform);

		Assert.Same(A64.Uxtb32, narrow.Instruction);
		Assert.Same(A64.Uxtb64, wide.Instruction);
		Assert.Same(value, narrow.Operand1);
		Assert.Same(value, wide.Operand1);
		var physical = new PhysicalRegisters(false);
		var w0 = physical.Allocate32(CPURegister.R0);
		var w1 = physical.Allocate32(CPURegister.R1);
		var x0 = physical.Allocate64(CPURegister.R0);
		var x1 = physical.Allocate64(CPURegister.R1);
		Assert.Equal(0x53001C20u, FloatingPointEncodingTests.EmitWord(new Node(A64.Uxtb32, w0, w1)));
		Assert.Equal(0xD3401C20u, FloatingPointEncodingTests.EmitWord(new Node(A64.Uxtb64, x0, x1)));
	}

	[Fact]
	public void WideNarrowExtensions_UseExpectedInstructionsAndEncodings()
	{
		var transform = CreateTransform(out var registers, out _, out _);
		var value = registers.Allocate32();
		var signedByte = CreateContext(IR.SignExtend8x64, registers.Allocate64(), value);
		var signedHalfword = CreateContext(IR.SignExtend16x64, registers.Allocate64(), value);
		var unsignedHalfword = CreateContext(IR.ZeroExtend16x64, registers.Allocate64(), value);

		SignExtend8x64.Instance.Transform(signedByte, transform);
		SignExtend16x64.Instance.Transform(signedHalfword, transform);
		ZeroExtend16x64.Instance.Transform(unsignedHalfword, transform);

		Assert.Same(A64.Sxtb64, signedByte.Instruction);
		Assert.Same(A64.Sxth64, signedHalfword.Instruction);
		Assert.Same(A64.Uxth64, unsignedHalfword.Instruction);
		Assert.Contains(SignExtend8x64.Instance, IRTransforms.List);
		Assert.Contains(SignExtend16x64.Instance, IRTransforms.List);
		Assert.Contains(ZeroExtend16x64.Instance, IRTransforms.List);
		var physical = new PhysicalRegisters(false);
		var x0 = physical.Allocate64(CPURegister.R0);
		var x1 = physical.Allocate64(CPURegister.R1);
		Assert.Equal(0x93401C20u, FloatingPointEncodingTests.EmitWord(new Node(A64.Sxtb64, x0, x1)));
		Assert.Equal(0x93403C20u, FloatingPointEncodingTests.EmitWord(new Node(A64.Sxth64, x0, x1)));
		Assert.Equal(0xD3403C20u, FloatingPointEncodingTests.EmitWord(new Node(A64.Uxth64, x0, x1)));
	}

	[Fact]
	public void ShiftLeft_UsesResultWidthAndValidImmediate()
	{
		var transform = CreateTransform(out var registers, out _, out _);
		var result = registers.Allocate32();
		var value = registers.Allocate32();
		var context = CreateContext(IR.ShiftLeft32, result, value, Operand.CreateConstant32(2));

		ShiftLeft32.Instance.Transform(context, transform);

		Assert.Same(A64.Lsl32, context.Instruction);
		Assert.Same(value, context.Operand1);
		Assert.Equal(2u, context.Operand2.ConstantUnsigned32);
	}

	[Fact]
	public void UnsignedAndArithmeticRightShift_UseDifferentInstructions()
	{
		var transform = CreateTransform(out var registers, out _, out _);
		var result = registers.Allocate64();
		var value = registers.Allocate32();
		var unsignedContext = CreateContext(IR.ShiftRight64, result, value, Operand.CreateConstant32(3));
		ShiftRight64.Instance.Transform(unsignedContext, transform);
		Assert.Same(A64.Lsr64, unsignedContext.Instruction);
		Assert.Same(A64.Mov32, unsignedContext.Node.Previous.Instruction);
		Assert.True(unsignedContext.Operand1.IsInt64);

		var arithmeticContext = CreateContext(IR.ArithShiftRight64, result, value, Operand.CreateConstant32(3));
		ArithShiftRight64.Instance.Transform(arithmeticContext, transform);
		Assert.Same(A64.Asr64, arithmeticContext.Instruction);
		Assert.Same(A64.Sxtw64, arithmeticContext.Node.Previous.Instruction);
		Assert.True(arithmeticContext.Operand1.IsInt64);
	}

	[Fact]
	public void Shift_RejectsOutOfRangeImmediate()
	{
		var transform = CreateTransform(out var registers, out _, out _);
		var result = registers.Allocate32();
		var value = registers.Allocate32();
		var context = CreateContext(IR.ShiftLeft32, result, value, Operand.CreateConstant32(32));
		Assert.Throws<CompilerException>(() => ShiftLeft32.Instance.Transform(context, transform));
	}

	[Fact]
	public void OptimizedIntegerLowerings_UseExpectedInstructions()
	{
		var transform = CreateTransform(out var registers, out _, out _);
		var result = registers.Allocate32();
		var wide = registers.Allocate64();
		var word = registers.Allocate32();
		var low = CreateContext(IR.GetLow32, result, wide);
		var extend = CreateContext(IR.ZeroExtend16x32, result, word);

		GetLow32.Instance.Transform(low, transform);
		ZeroExtend16x32.Instance.Transform(extend, transform);

		Assert.Same(A64.Mov32, low.Instruction);
		Assert.Same(wide, low.Operand1);
		Assert.Same(A64.Uxth32, extend.Instruction);
		Assert.Same(word, extend.Operand1);
		Assert.Contains(GetLow32.Instance, IRTransforms.List);
		Assert.Contains(ZeroExtend16x32.Instance, IRTransforms.List);
	}

	[Fact]
	public void UnsignedHighMultiply32_UsesFullProductAndExtractsHighWord()
	{
		var transform = CreateTransform(out var registers, out _, out _);
		var result = registers.Allocate32();
		var left = registers.Allocate32();
		var right = registers.Allocate32();
		var context = CreateContext(IR.MulHu32, result, left, right);

		MulHu32.Instance.Transform(context, transform);

		var shift = context.Node.Previous;
		var multiply = shift.Previous;
		Assert.Same(A64.Umull32, multiply.Instruction);
		Assert.Same(left, multiply.Operand1);
		Assert.Same(right, multiply.Operand2);
		Assert.Same(A64.Lsr64, shift.Instruction);
		Assert.Same(multiply.Result, shift.Operand1);
		Assert.Equal(32u, shift.Operand2.ConstantUnsigned32);
		Assert.Same(A64.Mov32, context.Instruction);
		Assert.Same(shift.Result, context.Operand1);
		Assert.Same(result, context.Result);
		Assert.Contains(MulHu32.Instance, IRTransforms.List);
	}

	[Fact]
	public void SignedHighMultiply32_UsesFullProductAndArithmeticShift()
	{
		var transform = CreateTransform(out var registers, out _, out _);
		var result = registers.Allocate32();
		var left = registers.Allocate32();
		var right = registers.Allocate32();
		var context = CreateContext(IR.MulHs32, result, left, right);

		MulHs32.Instance.Transform(context, transform);

		var shift = context.Node.Previous;
		var multiply = shift.Previous;
		Assert.Same(A64.Smull32, multiply.Instruction);
		Assert.Same(left, multiply.Operand1);
		Assert.Same(right, multiply.Operand2);
		Assert.Same(A64.Asr64, shift.Instruction);
		Assert.Same(multiply.Result, shift.Operand1);
		Assert.Equal(32u, shift.Operand2.ConstantUnsigned32);
		Assert.Same(A64.Mov32, context.Instruction);
		Assert.Same(shift.Result, context.Operand1);
		Assert.Same(result, context.Result);
		Assert.Contains(MulHs32.Instance, IRTransforms.List);
	}

	[Fact]
	public void MixedWidthComparison_Uses32BitCompareAnd64BitResult()
	{
		var transform = CreateTransform(out var registers, out _, out _);
		var result = registers.Allocate64();
		var left = registers.Allocate32();
		var right = registers.Allocate32();
		var context = CreateContext(IR.Compare32x64, result, left, right);
		context.ConditionCode = ConditionCode.UnsignedLess;

		Compare32x64.Instance.Transform(context, transform);

		Assert.Same(A64.Cmp32, context.Node.Previous.Instruction);
		Assert.Same(left, context.Node.Previous.Operand1);
		Assert.Same(right, context.Node.Previous.Operand2);
		Assert.Same(A64.CSet32, context.Instruction);
		Assert.Same(result, context.Result);
		Assert.Equal(ConditionCode.UnsignedLess, context.ConditionCode);
		Assert.Contains(Compare32x64.Instance, IRTransforms.List);
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void HighMultiply64_UsesSignednessAndWidensOperands(bool signed)
	{
		var transform = CreateTransform(out var registers, out _, out _);
		var result = registers.Allocate64();
		var left = registers.Allocate32();
		var context = CreateContext(signed ? IR.MulHs64 : IR.MulHu64, result, left, Operand.CreateConstant64(0x123456789UL));
		BaseIRTransform lowering = signed ? MulHs64.Instance : MulHu64.Instance;

		lowering.Transform(context, transform);

		Assert.Same(signed ? A64.Smulh : A64.Umulh, context.Instruction);
		Assert.Same(result, context.Result);
		Assert.True(context.Operand1.IsInt64);
		Assert.True(context.Operand2.IsInt64);
		Assert.Contains(lowering, IRTransforms.List);
		var node = context.Node.Previous;
		while (!node.IsBlockStartInstruction && node.Result != context.Operand1)
			node = node.Previous;
		Assert.Same(signed ? A64.Sxtw64 : A64.Mov32, node.Instruction);
		Assert.Same(left, node.Operand1);
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void SignExtendedWordParameter_UsesFrameAndSignedLoad(bool wideResult)
	{
		var transform = CreateTransform(out var registers, out var frame, out _);
		var result = wideResult ? registers.Allocate64() : registers.Allocate32();
		var offset = Operand.CreateConstant32(12);
		var context = CreateContext(IR.LoadParamSignExtend32x64, result, offset);

		LoadParamSignExtend32x64.Instance.Transform(context, transform);

		Assert.Same(A64.Ldrsw64, context.Instruction);
		Assert.Same(result, context.Result);
		Assert.Same(frame, context.Operand1);
		Assert.Equal(12ul, context.Operand2.ConstantUnsigned64);
		Assert.Contains(LoadParamSignExtend32x64.Instance, IRTransforms.List);
	}

	[Theory]
	[InlineData(0, false)]
	[InlineData(0, true)]
	[InlineData(1, false)]
	[InlineData(1, true)]
	[InlineData(2, false)]
	[InlineData(2, true)]
	[InlineData(3, false)]
	[InlineData(3, true)]
	[InlineData(4, false)]
	[InlineData(4, true)]
	public void ExtendedParameters_UseFrameAndMatchingLoad(int kind, bool wideResult)
	{
		var transform = CreateTransform(out var registers, out var frame, out _);
		var result = wideResult ? registers.Allocate64() : registers.Allocate32();
		var lowering = kind switch
		{
			0 => (IR.LoadParamSignExtend8x64, A64.Ldrsb64, (LoadParamExtended64)LoadParamSignExtend8x64.Instance),
			1 => (IR.LoadParamSignExtend16x64, A64.Ldrsh64, LoadParamSignExtend16x64.Instance),
			2 => (IR.LoadParamZeroExtend8x64, A64.Ldr8, LoadParamZeroExtend8x64.Instance),
			3 => (IR.LoadParamZeroExtend16x64, A64.Ldr16, LoadParamZeroExtend16x64.Instance),
			_ => (IR.LoadParamZeroExtend32x64, A64.Ldr32, LoadParamZeroExtend32x64.Instance)
		};
		var context = CreateContext(lowering.Item1, result, Operand.CreateConstant32(12));

		lowering.Item3.Transform(context, transform);

		Assert.Same(lowering.Item2, context.Instruction);
		Assert.Same(result, context.Result);
		Assert.Same(frame, context.Operand1);
		Assert.Equal(12ul, context.Operand2.ConstantUnsigned64);
		Assert.Contains(lowering.Item3, IRTransforms.List);
	}

	[Fact]
	public void UnsignedMultiply64_ZeroExtends32BitOperand()
	{
		var transform = CreateTransform(out var registers, out _, out _);
		var result = registers.Allocate64();
		var value = registers.Allocate32();
		var context = CreateContext(IR.MulUnsigned64, result, value, Operand.CreateConstant64(8));
		var original = context.Node;

		MulUnsigned64.Instance.Transform(context, transform);

		Assert.Same(A64.Mul64, context.Instruction);
		Assert.True(context.Operand1.IsInt64);
		Assert.True(context.Operand2.IsInt64);
		Assert.Same(A64.Mov32, original.Previous.Previous.Instruction);
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void ConditionalSelection_ComparesConditionAndSelectsValues(bool wide)
	{
		var transform = CreateTransform(out var registers, out _, out _);
		var result = wide ? registers.Allocate64() : registers.Allocate32();
		var condition = wide ? registers.Allocate64() : registers.Allocate32();
		var trueValue = wide ? registers.Allocate64() : registers.Allocate32();
		var falseValue = wide ? registers.Allocate64() : registers.Allocate32();
		var context = new Context(new BasicBlocks().CreateBlock().AfterFirst);
		context.SetInstruction(wide ? IR.IfThenElse64 : IR.IfThenElse32, result, condition, trueValue, falseValue);
		BaseIRTransform lowering = wide ? IfThenElse64.Instance : IfThenElse32.Instance;

		lowering.Transform(context, transform);

		Assert.Same(wide ? A64.Cmp64 : A64.Cmp32, context.Node.Previous.Instruction);
		Assert.Same(condition, context.Node.Previous.Operand1);
		Assert.True(context.Node.Previous.Operand2.IsConstantZero);
		Assert.Same(wide ? A64.CSel64 : A64.CSel32, context.Instruction);
		Assert.Equal(ConditionCode.NotEqual, context.ConditionCode);
		Assert.Same(trueValue, context.Operand1);
		Assert.Same(falseValue, context.Operand2);
		Assert.Contains(lowering, IRTransforms.List);
	}

	[Fact]
	public void Subtraction_CopiesStackPointerBeforeUsingItAsSecondOperand()
	{
		var transform = CreateTransform(out var registers, out _, out var stackPointer);
		var result = registers.Allocate64();
		var value = registers.Allocate64();
		var context = CreateContext(IR.Sub64, result, value, stackPointer);

		Sub64.Instance.Transform(context, transform);

		Assert.Same(A64.Sub64, context.Instruction);
		Assert.NotSame(stackPointer, context.Operand2);
		Assert.True(context.Operand2.IsVirtualRegister);
		Assert.Same(A64.Add64, context.Node.Previous.Instruction);
		Assert.Same(stackPointer, context.Node.Previous.Operand1);
		Assert.True(context.Node.Previous.Operand2.IsConstantZero);
	}

	[Fact]
	public void Addition_CopiesSecondStackPointerOperand()
	{
		var transform = CreateTransform(out var registers, out _, out var stackPointer);
		var result = registers.Allocate64();
		var context = CreateContext(IR.Add64, result, stackPointer, stackPointer);

		Add64.Instance.Transform(context, transform);

		Assert.Same(A64.AddExtended64, context.Instruction);
		Assert.Same(stackPointer, context.Operand1);
		Assert.NotSame(stackPointer, context.Operand2);
		Assert.True(context.Operand2.IsVirtualRegister);
		Assert.Same(A64.Add64, context.Node.Previous.Instruction);
		Assert.Same(stackPointer, context.Node.Previous.Operand1);
		Assert.True(context.Node.Previous.Operand2.IsConstantZero);
	}

	[Fact]
	public void RegisterMoves_PreserveDestinationWidth()
	{
		var physical = new PhysicalRegisters(false);
		var source = physical.Allocate64(CPURegister.R1);
		var wide = physical.Allocate64(CPURegister.R0);
		var narrow = physical.Allocate32(CPURegister.R0);
		Assert.Equal(0xAA0103E0u, FloatingPointEncodingTests.EmitWord(new Node(A64.Mov64, wide, source)));
		Assert.Equal(0x2A0103E0u, FloatingPointEncodingTests.EmitWord(new Node(A64.Mov32, narrow, source)));
	}

	[Fact]
	public void MoveFromStackPointer_UsesEncodableImmediateAddition()
	{
		var transform = CreateTransform(out var registers, out _, out var stackPointer);
		var result = registers.Allocate64();
		var context = CreateContext(IR.Move64, result, stackPointer);

		Move64.Instance.Transform(context, transform);

		Assert.Same(A64.Add64, context.Instruction);
		Assert.Same(stackPointer, context.Operand1);
		Assert.True(context.Operand2.IsConstantZero);
		var copy = context.Node;
		copy.Result = new PhysicalRegisters(false).Allocate64(CPURegister.R0);
		copy.Operand1 = new PhysicalRegisters(false).Allocate64(CPURegister.SP);
		Assert.Equal(0x910003E0u, FloatingPointEncodingTests.EmitWord(copy));
	}

	[Fact]
	public void ManagedPointerArithmetic_UsesNativeWidthOperations()
	{
		var transform = CreateTransform(out var registers, out _, out _);
		var result = registers.Allocate64();
		var left = registers.Allocate64();
		var right = registers.Allocate64();
		var add = CreateContext(IR.AddManagedPointer, result, left, right);
		var subtract = CreateContext(IR.SubManagedPointer, result, left, right);

		AddManagedPointer.Instance.Transform(add, transform);
		SubManagedPointer.Instance.Transform(subtract, transform);

		Assert.Same(A64.Add64, add.Instruction);
		Assert.Same(A64.Sub64, subtract.Instruction);
		Assert.Contains(AddManagedPointer.Instance, IRTransforms.List);
		Assert.Contains(SubManagedPointer.Instance, IRTransforms.List);
	}

	[Theory]
	[InlineData(0)]
	[InlineData(1)]
	[InlineData(2)]
	[InlineData(3)]
	public void CarryInput_UsesTwoOrderedArithmeticOperations(int kind)
	{
		var transform = CreateTransform(out var registers, out _, out _);
		var wide = kind % 2 != 0;
		var result = wide ? registers.Allocate64() : registers.Allocate32();
		var left = wide ? registers.Allocate64() : registers.Allocate32();
		var right = wide ? registers.Allocate64() : registers.Allocate32();
		var carry = wide ? registers.Allocate64() : registers.Allocate32();
		var ir = kind switch
		{
			0 => IR.AddCarryIn32,
			1 => IR.AddCarryIn64,
			2 => IR.SubCarryIn32,
			_ => IR.SubCarryIn64
		};
		var expected = kind switch
		{
			0 => A64.Add32,
			1 => A64.Add64,
			2 => A64.Sub32,
			_ => A64.Sub64
		};
		BaseIRTransform lowering = kind switch
		{
			0 => AddCarryIn32.Instance,
			1 => AddCarryIn64.Instance,
			2 => SubCarryIn32.Instance,
			_ => SubCarryIn64.Instance
		};
		var context = new Context(new BasicBlocks().CreateBlock().AfterFirst);
		context.SetInstruction(ir, result, left, right, carry);

		lowering.Transform(context, transform);

		Assert.Same(expected, context.Node.Previous.Instruction);
		Assert.Same(left, context.Node.Previous.Operand1);
		Assert.Same(right, context.Node.Previous.Operand2);
		Assert.Same(expected, context.Instruction);
		Assert.Same(context.Node.Previous.Result, context.Operand1);
		Assert.Same(carry, context.Operand2);
		Assert.Same(result, context.Result);
		Assert.Contains(lowering, IRTransforms.List);
	}

	[Theory]
	[InlineData(0)]
	[InlineData(1)]
	[InlineData(2)]
	[InlineData(3)]
	public void BitCopy_UsesMatchingDirectionAndWidth(int kind)
	{
		var transform = CreateTransform(out var registers, out _, out _);
		var integer = kind % 2 == 0 ? registers.Allocate32() : registers.Allocate64();
		var floating = kind % 2 == 0 ? registers.AllocateR4() : registers.AllocateR8();
		var ir = kind switch
		{
			0 => IR.BitCopy32ToR4,
			1 => IR.BitCopy64ToR8,
			2 => IR.BitCopyR4To32,
			_ => IR.BitCopyR8To64
		};
		var expected = kind switch
		{
			0 => A64.FMovFromInt32,
			1 => A64.FMovFromInt64,
			2 => A64.FMovToInt32,
			_ => A64.FMovToInt64
		};
		var toFloating = kind < 2;
		var context = CreateContext(ir, toFloating ? floating : integer, toFloating ? integer : floating);
		BaseIRTransform lowering = kind switch
		{
			0 => BitCopy32ToR4.Instance,
			1 => BitCopy64ToR8.Instance,
			2 => BitCopyR4To32.Instance,
			_ => BitCopyR8To64.Instance
		};

		lowering.Transform(context, transform);

		Assert.Same(expected, context.Instruction);
		Assert.Same(toFloating ? integer : floating, context.Operand1);
		Assert.Contains(lowering, IRTransforms.List);
	}

	[Fact]
	public void ConditionalSelect_EncodesWidthsAndValidatesOperands()
	{
		var physical = new PhysicalRegisters(false);
		var w0 = physical.Allocate32(CPURegister.R0);
		var w1 = physical.Allocate32(CPURegister.R1);
		var w2 = physical.Allocate32(CPURegister.R2);
		var x0 = physical.Allocate64(CPURegister.R0);
		var x1 = physical.Allocate64(CPURegister.R1);
		var x2 = physical.Allocate64(CPURegister.R2);
		Assert.Equal(0x1A821020u, FloatingPointEncodingTests.EmitWord(new Node(A64.CSel32, w0, w1, w2) { ConditionCode = ConditionCode.NotEqual }));
		Assert.Equal(0x9A821020u, FloatingPointEncodingTests.EmitWord(new Node(A64.CSel64, x0, x1, x2) { ConditionCode = ConditionCode.NotEqual }));
		Assert.Throws<CompilerException>(() => FloatingPointEncodingTests.EmitWord(new Node(A64.CSel32, x0, x1, x2) { ConditionCode = ConditionCode.NotEqual }));
		Assert.Throws<CompilerException>(() => FloatingPointEncodingTests.EmitWord(new Node(A64.CSel64, w0, w1, w2) { ConditionCode = ConditionCode.NotEqual }));
	}

	private static Transform CreateTransform(out VirtualRegisters registers, out Operand frame, out Operand stackPointer)
	{
		registers = new VirtualRegisters(false);
		var physical = new PhysicalRegisters(false);
		frame = physical.Allocate64(CPURegister.FP);
		stackPointer = physical.Allocate64(CPURegister.SP);
		var method = (MethodCompiler)RuntimeHelpers.GetUninitializedObject(typeof(MethodCompiler));
		SetProperty(method, "PhysicalRegisters", physical);
		SetProperty(method, "VirtualRegisters", registers);
		SetProperty(method, "StackFrame", frame);
		SetProperty(method, "StackPointer", stackPointer);
		var transform = new Transform();
		SetProperty(transform, "MethodCompiler", method);
		SetProperty(transform, "VirtualRegisters", registers);
		SetProperty(transform, "PhysicalRegisters", physical);
		return transform;
	}

	private static Context CreateContext(BaseInstruction instruction, Operand result, params Operand[] operands)
	{
		var block = new BasicBlocks().CreateBlock();
		var context = new Context(block.AfterFirst);
		switch (operands.Length)
		{
			case 1: context.SetInstruction(instruction, result, operands[0]); break;
			case 2: context.SetInstruction(instruction, result, operands[0], operands[1]); break;
			default: throw new ArgumentOutOfRangeException(nameof(operands));
		}
		return context;
	}

	private static void SetProperty(object instance, string name, object value)
	{
		instance.GetType().GetField($"<{name}>k__BackingField", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(instance, value);
	}
}
