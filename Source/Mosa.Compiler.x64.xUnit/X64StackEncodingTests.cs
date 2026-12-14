// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Runtime.CompilerServices;
using Mosa.Compiler.Framework;
using Mosa.Compiler.Framework.Linker;
using Mosa.Compiler.x64;
using Xunit;

namespace Mosa.Compiler.x64.xUnit;

public class X64StackEncodingTests
{
	[Theory]
	[InlineData(false, new byte[] { 0x55 }, new byte[] { 0x5d })]
	[InlineData(true, new byte[] { 0x41, 0x54 }, new byte[] { 0x41, 0x5c })]
	public void PushAndPopUseCorrectOpcodesAndRegisterExtension(bool extended, byte[] push, byte[] pop)
	{
		var registers = new PhysicalRegisters(false);
		var register = registers.Allocate64(extended ? CPURegister.R12 : CPURegister.RBP);
		var node = new BasicBlocks().CreateBlock().AfterFirst;
		node.SetInstruction(X64.Push64, null, register);
		Assert.Equal(push, Encode(node));
		node.SetInstruction(X64.Pop64, register);
		Assert.Equal(pop, Encode(node));
	}

	[Fact]
	public void Extending32BitValuesUsesAll32SourceBits()
	{
		var registers = new PhysicalRegisters(false);
		var destination = registers.Allocate64(CPURegister.R9);
		var source = registers.Allocate32(CPURegister.R10);
		var address = registers.Allocate64(CPURegister.RBX);
		var node = new BasicBlocks().CreateBlock().AfterFirst;
		node.SetInstruction(X64.Movzx32To64, destination, source);
		Assert.Equal(new byte[] { 0x45, 0x8b, 0xca }, Encode(node));
		node.SetInstruction(X64.Movsx32To64, destination, source);
		Assert.Equal(new byte[] { 0x4d, 0x63, 0xca }, Encode(node));
		node.SetInstruction(X64.MovzxLoad32, destination, address, Operand.Constant32_0);
		Assert.Equal(new byte[] { 0x44, 0x8b, 0x0b }, Encode(node));
		node.SetInstruction(X64.MovsxLoad32, destination, address, Operand.Constant32_0);
		Assert.Equal(new byte[] { 0x4c, 0x63, 0x0b }, Encode(node));
	}

	[Theory]
	[InlineData(false, new byte[] { 0x48, 0x0f, 0x94, 0xc6 })]
	[InlineData(true, new byte[] { 0x49, 0x0f, 0x94, 0xc0 })]
	public void SetccAddressesTheCorrectLowByteRegister(bool extended, byte[] expected)
	{
		var registers = new PhysicalRegisters(false);
		var register = registers.Allocate32(extended ? CPURegister.R8 : CPURegister.RSI);
		var node = new BasicBlocks().CreateBlock().AfterFirst;
		node.SetInstruction(X64.Setcc, register);
		node.ConditionCode = ConditionCode.Equal;
		Assert.Equal(expected, Encode(node));
	}

	[Theory]
	[InlineData(false, new byte[] { 0x66, 0x48, 0x0f, 0x7e, 0xc0 })]
	[InlineData(true, new byte[] { 0x66, 0x4d, 0x0f, 0x7e, 0xc1 })]
	public void MoveXmmToIntegerPlacesMandatoryPrefixBeforeRex(bool extended, byte[] expected)
	{
		var registers = new PhysicalRegisters(false);
		var destination = registers.Allocate64(extended ? CPURegister.R9 : CPURegister.RAX);
		var source = registers.AllocateR8(extended ? CPURegister.XMM8 : CPURegister.XMM0);
		var node = new BasicBlocks().CreateBlock().AfterFirst;
		node.SetInstruction(X64.Movdi64sd, destination, source);
		Assert.Equal(expected, Encode(node));
	}

	[Fact]
	public void Lea64EncodesSmallDisplacementsAndExtendedRegisters()
	{
		var registers = new PhysicalRegisters(false);
		var node = new BasicBlocks().CreateBlock().AfterFirst;
		var result = registers.Allocate64(CPURegister.R9);
		var rax = registers.Allocate64(CPURegister.RAX);
		var rsp = registers.Allocate64(CPURegister.RSP);
		var r10 = registers.Allocate64(CPURegister.R10);

		node.SetInstruction(X64.Lea64, result, rax, Operand.Constant64_0, Operand.Constant64_1, Operand.CreateConstant64(4));
		Assert.Equal(new byte[] { 0x4c, 0x8d, 0x48, 0x04 }, Encode(node));
		node.SetInstruction(X64.Lea64, result, rsp, Operand.Constant64_0, Operand.Constant64_1, Operand.CreateConstant64(8));
		Assert.Equal(new byte[] { 0x4c, 0x8d, 0x4c, 0x24, 0x08 }, Encode(node));
		node.SetInstruction(X64.Lea64, result, r10, rax, Operand.Constant64_1, Operand.Constant64_0);
		Assert.Equal(new byte[] { 0x4d, 0x8d, 0x0c, 0x02 }, Encode(node));
		node.SetInstruction(X64.Lea64, result, rax, r10, Operand.Constant64_1, Operand.Constant64_0);
		Assert.Equal(new byte[] { 0x4e, 0x8d, 0x0c, 0x10 }, Encode(node));
		var r12 = registers.Allocate64(CPURegister.R12);
		var r13 = registers.Allocate64(CPURegister.R13);
		node.SetInstruction(X64.Lea64, result, r12, Operand.Constant64_0, Operand.Constant64_1, Operand.CreateConstant64(8));
		Assert.Equal(new byte[] { 0x4d, 0x8d, 0x4c, 0x24, 0x08 }, Encode(node));
		node.SetInstruction(X64.Lea64, result, r13, Operand.Constant64_0, Operand.Constant64_1, Operand.Constant64_0);
		Assert.Equal(new byte[] { 0x4d, 0x8d, 0x4d, 0x00 }, Encode(node));
		node.SetInstruction(X64.Lea64, result, r13, r10, Operand.CreateConstant64(2), Operand.Constant64_0);
		Assert.Equal(new byte[] { 0x4f, 0x8d, 0x4c, 0x55, 0x00 }, Encode(node));
	}

	[Fact]
	public void Lea32EncodesSmallDisplacementsAndExtendedRegisters()
	{
		var registers = new PhysicalRegisters(false);
		var node = new BasicBlocks().CreateBlock().AfterFirst;
		var result = registers.Allocate32(CPURegister.R9);
		var rax = registers.Allocate32(CPURegister.RAX);
		var rsp = registers.Allocate32(CPURegister.RSP);
		var r10 = registers.Allocate32(CPURegister.R10);

		node.SetInstruction(X64.Lea32, result, rax, Operand.Constant32_0, Operand.Constant32_1, Operand.CreateConstant32(4));
		Assert.Equal(new byte[] { 0x44, 0x8d, 0x48, 0x04 }, Encode(node));
		node.SetInstruction(X64.Lea32, result, rsp, Operand.Constant32_0, Operand.Constant32_1, Operand.CreateConstant32(8));
		Assert.Equal(new byte[] { 0x44, 0x8d, 0x4c, 0x24, 0x08 }, Encode(node));
		node.SetInstruction(X64.Lea32, result, r10, rax, Operand.Constant32_1, Operand.Constant32_0);
		Assert.Equal(new byte[] { 0x45, 0x8d, 0x0c, 0x02 }, Encode(node));
		node.SetInstruction(X64.Lea32, result, rax, r10, Operand.Constant32_1, Operand.Constant32_0);
		Assert.Equal(new byte[] { 0x46, 0x8d, 0x0c, 0x10 }, Encode(node));
		var r12 = registers.Allocate32(CPURegister.R12);
		var r13 = registers.Allocate32(CPURegister.R13);
		node.SetInstruction(X64.Lea32, result, r12, Operand.Constant32_0, Operand.Constant32_1, Operand.CreateConstant32(8));
		Assert.Equal(new byte[] { 0x45, 0x8d, 0x4c, 0x24, 0x08 }, Encode(node));
		node.SetInstruction(X64.Lea32, result, r13, Operand.Constant32_0, Operand.Constant32_1, Operand.Constant32_0);
		Assert.Equal(new byte[] { 0x45, 0x8d, 0x4d, 0x00 }, Encode(node));
		node.SetInstruction(X64.Lea32, result, r13, r10, Operand.CreateConstant32(2), Operand.Constant32_0);
		Assert.Equal(new byte[] { 0x47, 0x8d, 0x4c, 0x55, 0x00 }, Encode(node));
	}

	[Fact]
	public void Move64RetainsTheEntireImmediate()
	{
		var registers = new PhysicalRegisters(false);
		var register = registers.Allocate64(CPURegister.R9);
		var node = new BasicBlocks().CreateBlock().AfterFirst;
		node.SetInstruction(X64.Mov64, register, Operand.CreateConstant64(0x1234567887654321UL));
		Assert.Equal(new byte[] { 0x49, 0xb9, 0x21, 0x43, 0x65, 0x87, 0x78, 0x56, 0x34, 0x12 }, Encode(node));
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
