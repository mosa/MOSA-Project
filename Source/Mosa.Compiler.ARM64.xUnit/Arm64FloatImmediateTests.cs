// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.ARM64;
using Mosa.Compiler.Common.Exceptions;
using Xunit;
using A64 = Mosa.Compiler.ARM64.ARM64;
using Arm64Transform = Mosa.Compiler.ARM64.Transforms.BaseARM32Transform;

namespace Mosa.Compiler.ARM64.xUnit;

public class Arm64FloatImmediateTests
{
	private static double ExpandImmediate(int immediate)
	{
		var exponent = (immediate >> 4) & 3;
		exponent += (immediate & 0x40) != 0 ? -3 : 1;
		var value = Math.ScaleB(1.0 + (immediate & 15) / 16.0, exponent);
		return (immediate & 0x80) != 0 ? -value : value;
	}

	[Fact]
	public void EveryArchitecturalModifiedImmediateRoundTripsInBothPrecisions()
	{
		for (var immediate = 0; immediate < 256; immediate++)
		{
			var value = ExpandImmediate(immediate);
			Assert.True(FloatImmediate.TryEncode((float)value, out var actual32));
			Assert.True(FloatImmediate.TryEncode(value, out var actual64));
			Assert.Equal((byte)immediate, actual32);
			Assert.Equal((byte)immediate, actual64);
		}
		Assert.False(FloatImmediate.TryEncode(0.0f, out _));
		Assert.False(FloatImmediate.TryEncode(-0.0, out _));
		Assert.False(FloatImmediate.TryEncode(float.NaN, out _));
		Assert.False(FloatImmediate.TryEncode(double.PositiveInfinity, out _));
		Assert.False(FloatImmediate.TryEncode(1.1, out _));
	}

	[Theory]
	[InlineData(0x00000000u)]
	[InlineData(0x80000000u)]
	[InlineData(0x3F800000u)]
	[InlineData(0x3F8CCCCDu)]
	[InlineData(0x7F800000u)]
	[InlineData(0x7FC12345u)]
	public void SingleConstants_MaterializeExactBits(uint expected)
	{
		var operand = Operand.CreateConstantR4(BitConverter.Int32BitsToSingle(unchecked((int)expected)));
		Assert.Equal(expected, unchecked((uint)BitConverter.SingleToInt32Bits(operand.ConstantFloat)));
		Assert.Equal((ulong)expected, Materialize(operand));
	}

	[Theory]
	[InlineData(0x0000000000000000ul)]
	[InlineData(0x8000000000000000ul)]
	[InlineData(0x3FF0000000000000ul)]
	[InlineData(0x3FF199999999999Aul)]
	[InlineData(0x7FF0000000000000ul)]
	[InlineData(0x7FF8123456789ABCul)]
	public void DoubleConstants_MaterializeExactBits(ulong expected)
	{
		var operand = Operand.CreateConstantR8(BitConverter.Int64BitsToDouble(unchecked((long)expected)));
		Assert.Equal(expected, unchecked((ulong)BitConverter.DoubleToInt64Bits(operand.ConstantDouble)));
		Assert.Equal(expected, Materialize(operand));
	}

	[Fact]
	public void FloatLowering_MaterializesBothOperandsAndStoreValues()
	{
		var transform = new Transform();
		var virtuals = new VirtualRegisters(false);
		Arm64FloatingPointEncodingTests.SetProperty(transform, "VirtualRegisters", virtuals);
		var block = new BasicBlocks().CreateBlock();
		var context = new Context(block.AfterFirst);
		var result = virtuals.AllocateR4();
		context.SetInstruction(IR.AddR4, result, Operand.CreateConstantR4(1f), Operand.CreateConstantR4(2f));
		Arm64Transform.Translate(transform, context, A64.FAdd32, false);
		Assert.Same(A64.FMovImmediate32, block.AfterFirst.Instruction);
		Assert.Same(A64.FMovImmediate32, block.AfterFirst.Next.Instruction);
		Assert.Same(A64.FAdd32, context.Instruction);
		Assert.Same(block.AfterFirst.Result, context.Operand1);
		Assert.Same(block.AfterFirst.Next.Result, context.Operand2);

		var storeBlock = new BasicBlocks().CreateBlock();
		storeBlock.AfterFirst.SetInstruction(IR.Nop);
		var store = new Context(storeBlock.AfterFirst);
		Arm64Transform.TransformStore(transform, store, A64.FStr64, virtuals.Allocate64(), Operand.Constant32_0, Operand.CreateConstantR8(1.0));
		Assert.Same(A64.FMovImmediate64, storeBlock.AfterFirst.Instruction);
		Assert.Same(A64.FStr64, store.Instruction);
		Assert.Same(storeBlock.AfterFirst.Result, store.Operand3);
		Assert.True(store.Operand2.IsResolvedConstant);
		Assert.Equal(0x70u, Arm64Transform.ConvertFloatToImm(transform, Operand.CreateConstantR8(1.0)).ConstantUnsigned32);
		Assert.Throws<CompilerException>(() => Arm64Transform.ConvertFloatToImm(transform, Operand.CreateConstantR4(0f)));
	}

	private static ulong Materialize(Operand operand)
	{
		var transform = new Transform();
		Arm64FloatingPointEncodingTests.SetProperty(transform, "VirtualRegisters", new VirtualRegisters(false));
		var block = new BasicBlocks().CreateBlock();
		block.AfterFirst.SetInstruction(IR.Nop);
		var result = Arm64Transform.MoveConstantToFloatRegister(transform, new Context(block.AfterFirst), operand);
		var registers = new PhysicalRegisters(false);
		var fp = operand.IsR4 ? registers.AllocateR4(CPURegister.d3) : registers.AllocateR8(CPURegister.d3);
		var integer = operand.IsR4 ? registers.Allocate32(CPURegister.R3) : registers.Allocate64(CPURegister.R3);
		Operand integerValue = null;
		ulong bits = 0;
		var wroteFloat = false;
		for (var node = block.AfterFirst; node.Instruction != IR.Nop; node = node.Next)
		{
			if (node.Instruction == A64.FMovImmediate32 || node.Instruction == A64.FMovImmediate64)
			{
				Assert.Same(result, node.Result);
				var word = Arm64FloatingPointEncodingTests.EmitWord(new Node(node.Instruction, fp, node.Operand1));
				var value = ExpandImmediate((int)((word >> 13) & 0xFF));
				bits = operand.IsR4 ? unchecked((uint)BitConverter.SingleToInt32Bits((float)value)) : unchecked((ulong)BitConverter.DoubleToInt64Bits(value));
				wroteFloat = true;
			}
			else if (node.Instruction == A64.FMovFromInt32 || node.Instruction == A64.FMovFromInt64)
			{
				Assert.Same(result, node.Result);
				Assert.Same(integerValue, node.Operand1);
				Arm64FloatingPointEncodingTests.EmitWord(new Node(node.Instruction, fp, integer));
				wroteFloat = true;
			}
			else
			{
				var isMoveKeep = node.OperandCount == 2;
				if (isMoveKeep)
					Assert.Same(node.Result, node.Operand1);
				integerValue = node.Result;
				var immediate = isMoveKeep ? node.Operand2 : node.Operand1;
				var encoded = isMoveKeep ? new Node(node.Instruction, integer, integer, immediate) : new Node(node.Instruction, integer, immediate);
				var word = Arm64FloatingPointEncodingTests.EmitWord(encoded);
				var shift = (int)((word >> 21) & 3) * 16;
				var mask = 0xFFFFul << shift;
				bits = (bits & ~mask) | (((ulong)(word >> 5) & 0xFFFF) << shift);
			}
		}
		Assert.True(wroteFloat);
		return bits;
	}
}
