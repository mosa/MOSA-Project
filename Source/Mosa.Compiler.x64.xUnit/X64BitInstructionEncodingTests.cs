// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Runtime.CompilerServices;
using Mosa.Compiler.Framework;
using Mosa.Compiler.Framework.Linker;
using Mosa.Compiler.x64;
using Xunit;

namespace Mosa.Compiler.x64.xUnit;

public class X64BitInstructionEncodingTests
{
	[Fact]
	public void PopcntLzcntAndTzcntEncodeBothOperandWidths()
	{
		var registers = new PhysicalRegisters(false);
		var source32 = registers.Allocate32(CPURegister.R9);
		var result32 = registers.Allocate32(CPURegister.R10);
		var source64 = registers.Allocate64(CPURegister.R9);
		var result64 = registers.Allocate64(CPURegister.R10);

		Assert.Equal(new byte[] { 0x45, 0xF3, 0x0F, 0xB8, 0xD1 }, Encode(X64.Popcnt32, result32, source32));
		Assert.Equal(new byte[] { 0x4D, 0xF3, 0x0F, 0xB8, 0xD1 }, Encode(X64.Popcnt64, result64, source64));
		Assert.Equal(new byte[] { 0x45, 0xF3, 0x0F, 0xBD, 0xD1 }, Encode(X64.Lzcnt32, result32, source32));
		Assert.Equal(new byte[] { 0x4D, 0xF3, 0x0F, 0xBD, 0xD1 }, Encode(X64.Lzcnt64, result64, source64));
		Assert.Equal(new byte[] { 0x45, 0xF3, 0x0F, 0xBC, 0xD1 }, Encode(X64.Tzcnt32, result32, source32));
		Assert.Equal(new byte[] { 0x4D, 0xF3, 0x0F, 0xBC, 0xD1 }, Encode(X64.Tzcnt64, result64, source64));
	}

	[Fact]
	public void AndNEncodesBothOperandWidths()
	{
		var registers = new PhysicalRegisters(false);
		var first32 = registers.Allocate32(CPURegister.R11);
		var second32 = registers.Allocate32(CPURegister.R9);
		var result32 = registers.Allocate32(CPURegister.R10);
		var first64 = registers.Allocate64(CPURegister.R11);
		var second64 = registers.Allocate64(CPURegister.R9);
		var result64 = registers.Allocate64(CPURegister.R10);

		Assert.Equal(new byte[] { 0xC4, 0x42, 0x20, 0xF2, 0xD1 }, Encode(X64.AndN32, result32, first32, second32));
		Assert.Equal(new byte[] { 0xC4, 0x42, 0xA0, 0xF2, 0xD1 }, Encode(X64.AndN64, result64, first64, second64));
	}

	[Fact]
	public void Bmi2ShiftsEncodeWidthAndMandatoryPrefix()
	{
		var registers = new PhysicalRegisters(false);
		var value32 = registers.Allocate32(CPURegister.R9);
		var count32 = registers.Allocate32(CPURegister.R11);
		var result32 = registers.Allocate32(CPURegister.R10);
		var value64 = registers.Allocate64(CPURegister.R9);
		var count64 = registers.Allocate64(CPURegister.R11);
		var result64 = registers.Allocate64(CPURegister.R10);

		Assert.Equal(new byte[] { 0xC4, 0x42, 0x22, 0xF7, 0xD1 }, Encode(X64.Sarx32, result32, value32, count32));
		Assert.Equal(new byte[] { 0xC4, 0x42, 0xA2, 0xF7, 0xD1 }, Encode(X64.Sarx64, result64, value64, count64));
		Assert.Equal(new byte[] { 0xC4, 0x42, 0x21, 0xF7, 0xD1 }, Encode(X64.Shlx32, result32, value32, count32));
		Assert.Equal(new byte[] { 0xC4, 0x42, 0xA1, 0xF7, 0xD1 }, Encode(X64.Shlx64, result64, value64, count64));
		Assert.Equal(new byte[] { 0xC4, 0x42, 0x23, 0xF7, 0xD1 }, Encode(X64.Shrx32, result32, value32, count32));
		Assert.Equal(new byte[] { 0xC4, 0x42, 0xA3, 0xF7, 0xD1 }, Encode(X64.Shrx64, result64, value64, count64));
	}

	[Fact]
	public void RdSeedEncodesRegisterDestinationsAtBothWidths()
	{
		var registers = new PhysicalRegisters(false);
		var result32 = registers.Allocate32(CPURegister.R10);
		var result64 = registers.Allocate64(CPURegister.R10);
		var node = new BasicBlocks().CreateBlock().AfterFirst;

		node.SetInstruction(X64.RdSeed32, result32);
		Assert.Equal(new byte[] { 0x41, 0xF3, 0x0F, 0xC7, 0xFA }, Encode(node));

		node.SetInstruction(X64.RdSeed64, result64);
		Assert.Equal(new byte[] { 0x49, 0xF3, 0x0F, 0xC7, 0xFA }, Encode(node));
	}

	[Fact]
	public void NegationDefinesStatusFlagsAtBothWidths()
	{
		foreach (var instruction in new[] { X64.Neg32, X64.Neg64 })
		{
			Assert.True(instruction.IsCarryFlagModified);
			Assert.True(instruction.IsZeroFlagModified);
			Assert.True(instruction.IsSignFlagModified);
			Assert.True(instruction.IsOverflowFlagModified);
			Assert.True(instruction.IsParityFlagModified);
			Assert.False(instruction.IsCarryFlagUndefined);
		}
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void BlsrEncodesDestinationInVexAndSourceInModRm(bool is64Bit)
	{
		var registers = new PhysicalRegisters(false);
		var result = is64Bit ? registers.Allocate64(CPURegister.R10) : registers.Allocate32(CPURegister.R10);
		var source = is64Bit ? registers.Allocate64(CPURegister.R9) : registers.Allocate32(CPURegister.R9);

		Assert.Equal(new byte[] { 0xC4, 0xC2, is64Bit ? (byte)0xA8 : (byte)0x28, 0xF3, 0xC9 },
			Encode(is64Bit ? X64.Blsr64 : X64.Blsr32, result, source));
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void BlsiAndBextrEncodeExtendedRegisters(bool is64Bit)
	{
		var registers = new PhysicalRegisters(false);
		var result = is64Bit ? registers.Allocate64(CPURegister.R10) : registers.Allocate32(CPURegister.R10);
		var value = is64Bit ? registers.Allocate64(CPURegister.R9) : registers.Allocate32(CPURegister.R9);
		var control = is64Bit ? registers.Allocate64(CPURegister.R11) : registers.Allocate32(CPURegister.R11);

		Assert.Equal(new byte[] { 0xC4, 0xC2, is64Bit ? (byte)0xA8 : (byte)0x28, 0xF3, 0xD9 },
			Encode(is64Bit ? X64.Blsi64 : X64.Blsi32, result, value));
		Assert.Equal(new byte[] { 0xC4, 0x42, is64Bit ? (byte)0xA0 : (byte)0x20, 0xF7, 0xD1 },
			Encode(is64Bit ? X64.Bextr64 : X64.Bextr32, result, value, control));
	}

	private static byte[] Encode(BaseInstruction instruction, Operand result, Operand operand1)
	{
		var node = new BasicBlocks().CreateBlock().AfterFirst;
		node.SetInstruction(instruction, result, operand1);
		return Encode(node);
	}

	private static byte[] Encode(BaseInstruction instruction, Operand result, Operand operand1, Operand operand2)
	{
		var node = new BasicBlocks().CreateBlock().AfterFirst;
		node.SetInstruction(instruction, result, operand1, operand2);
		return Encode(node);
	}

	private static byte[] Encode(Node node)
	{
		using var stream = new MemoryStream();
		var encoder = new OpcodeEncoder(8);
		var linker = (MosaLinker)RuntimeHelpers.GetUninitializedObject(typeof(MosaLinker));
		_ = new CodeEmitter("test", linker, stream, encoder);
		node.Instruction.Emit(node, encoder);
		return stream.ToArray();
	}
}
