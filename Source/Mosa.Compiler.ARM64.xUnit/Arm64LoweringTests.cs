// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Reflection;
using System.Runtime.CompilerServices;
using Mosa.Compiler.ARM64.Transforms.BaseIR;
using Mosa.Compiler.Common.Exceptions;
using Xunit;
using A64 = Mosa.Compiler.ARM64.ARM64;

namespace Mosa.Compiler.ARM64.xUnit;

public sealed class Arm64LoweringTests
{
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
		Assert.Equal(0x13001C20u, Arm64FloatingPointEncodingTests.EmitWord(new Node(A64.Sxtb32, w0, w1)));
		Assert.Equal(0x13003C20u, Arm64FloatingPointEncodingTests.EmitWord(new Node(A64.Sxth32, w0, w1)));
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
