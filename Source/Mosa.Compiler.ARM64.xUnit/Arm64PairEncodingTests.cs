// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.ARM64;
using Mosa.Compiler.Common.Exceptions;
using Xunit;
using A64 = Mosa.Compiler.ARM64.ARM64;

namespace Mosa.Compiler.ARM64.xUnit;

public class Arm64PairEncodingTests
{
	private static uint Emit(Node node) => Arm64FloatingPointEncodingTests.EmitWord(node);

	private static Node Load(BaseInstruction instruction, Operand first, Operand second, Operand address, Operand offset)
	{
		return new Node(instruction) { Result = first, Result2 = second, Operand1 = address, Operand2 = offset };
	}

	private static Node Store(BaseInstruction instruction, Operand first, Operand second, Operand address, Operand offset)
	{
		return new Node(instruction) { Operand1 = address, Operand2 = offset, Operand3 = first, Operand4 = second };
	}

	[Fact]
	public void PairInstructions_EncodeSignedScaledBoundaryOffsets()
	{
		var registers = new PhysicalRegisters(false);
		var w3 = registers.Allocate32(CPURegister.R3);
		var w5 = registers.Allocate32(CPURegister.R5);
		var x3 = registers.Allocate64(CPURegister.R3);
		var x5 = registers.Allocate64(CPURegister.R5);
		var x4 = registers.Allocate64(CPURegister.R4);
		var sp = registers.Allocate64(CPURegister.SP);
		Assert.Equal(0x29601483u, Emit(Load(A64.Ldp32, w3, w5, x4, Operand.CreateConstant32(-256))));
		Assert.Equal(0x295F9483u, Emit(Load(A64.Ldp32, w3, w5, x4, Operand.CreateConstant32(252))));
		Assert.Equal(0x29201483u, Emit(Store(A64.Stp32, w3, w5, x4, Operand.CreateConstant32(-256))));
		Assert.Equal(0x291F97E3u, Emit(Store(A64.Stp32, w3, w5, sp, Operand.CreateConstant32(252))));
		Assert.Equal(0x29401483u, Emit(Load(A64.Ldp32, w3, w5, x4, Operand.Constant32_0)));
		Assert.Equal(0xA9601483u, Emit(Load(A64.Ldp64, x3, x5, x4, Operand.CreateConstant64(-512L))));
		Assert.Equal(0xA9601483u, Emit(Load(A64.Ldp64, x3, x5, x4, Operand.CreateConstant32(-512))));
		Assert.Equal(0xA95F97E3u, Emit(Load(A64.Ldp64, x3, x5, sp, Operand.CreateConstant64(504L))));
		Assert.Equal(0xA9201483u, Emit(Store(A64.Stp64, x3, x5, x4, Operand.CreateConstant64(-512L))));
		Assert.Equal(0xA91F97E3u, Emit(Store(A64.Stp64, x3, x5, sp, Operand.CreateConstant64(504L))));
		Assert.True(A64.Ldp32.IsMemoryRead);
		Assert.True(A64.Stp64.IsMemoryWrite);
	}

	[Fact]
	public void PairInstructions_RejectInvalidOffsetsAndRegisterKinds()
	{
		var registers = new PhysicalRegisters(false);
		var w3 = registers.Allocate32(CPURegister.R3);
		var w5 = registers.Allocate32(CPURegister.R5);
		var x3 = registers.Allocate64(CPURegister.R3);
		var x5 = registers.Allocate64(CPURegister.R5);
		var x4 = registers.Allocate64(CPURegister.R4);
		Assert.Throws<CompilerException>(() => Emit(Load(A64.Ldp32, w3, w5, x4, Operand.CreateConstant32(-260))));
		Assert.Throws<CompilerException>(() => Emit(Load(A64.Ldp32, w3, w5, x4, Operand.CreateConstant32(256))));
		Assert.Throws<CompilerException>(() => Emit(Load(A64.Ldp64, x3, x5, x4, Operand.CreateConstant64(-520L))));
		Assert.Throws<CompilerException>(() => Emit(Store(A64.Stp64, x3, x5, x4, Operand.CreateConstant64(512L))));
		Assert.Throws<CompilerException>(() => Emit(Store(A64.Stp32, w3, w5, x4, Operand.CreateConstant32(1))));
		Assert.Throws<CompilerException>(() => Emit(Store(A64.Stp64, x3, x5, x4, Operand.CreateConstant32(-4))));
		Assert.Throws<CompilerException>(() => Emit(Load(A64.Ldp32, w3, w3, x4, Operand.Constant32_0)));
		Assert.Throws<CompilerException>(() => Emit(Load(A64.Ldp64, x3, w5, x4, Operand.Constant32_0)));
		Assert.Throws<CompilerException>(() => Emit(Load(A64.Ldp64, x3, registers.Allocate64(CPURegister.SP), x4, Operand.Constant32_0)));
		Assert.Throws<CompilerException>(() => Emit(Store(A64.Stp64, x3, x5, w3, Operand.Constant32_0)));
		Assert.Throws<CompilerException>(() => Emit(Store(A64.Stp64, x3, registers.Allocate64(CPURegister.SP), x4, Operand.Constant32_0)));
		Assert.Throws<CompilerException>(() => Emit(Load(A64.Ldp64, x3, x5, x4, Operand.CreateLabel("symbol", false))));
	}
}
