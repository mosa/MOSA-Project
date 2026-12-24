// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.ARM64;
using Mosa.Compiler.Common.Exceptions;
using Xunit;
using A64 = Mosa.Compiler.ARM64.ARM64;

namespace Mosa.Compiler.ARM64.xUnit;

public class MultiplyEncodingTests
{
	private static uint Emit(Node node) => FloatingPointEncodingTests.EmitWord(node);

	private static Node Accumulate(BaseInstruction instruction, Operand result, Operand left, Operand right, Operand accumulator)
	{
		return new Node(instruction) { Result = result, Operand1 = left, Operand2 = right, Operand3 = accumulator };
	}

// These cases require multiply instructions not yet present in the ARM64 backend.
#if ARM64_EXTENDED_MULTIPLY
	[Fact]
	public void MultiplySubtract_EncodesBothWidthsAndLongVariants()
	{
		var regs = new PhysicalRegisters(false);
		var w3 = regs.Allocate32(CPURegister.R3);
		var w4 = regs.Allocate32(CPURegister.R4);
		var w5 = regs.Allocate32(CPURegister.R5);
		var w6 = regs.Allocate32(CPURegister.R6);
		var x3 = regs.Allocate64(CPURegister.R3);
		var x4 = regs.Allocate64(CPURegister.R4);
		var x5 = regs.Allocate64(CPURegister.R5);
		var x6 = regs.Allocate64(CPURegister.R6);
		Assert.Equal(0x1B059883u, Emit(Accumulate(A64.Msub32, w3, w4, w5, w6)));
		Assert.Equal(0x9B059883u, Emit(Accumulate(A64.Msub64, x3, x4, x5, x6)));
		Assert.Equal(0x9B259883u, Emit(Accumulate(A64.Smsubl, x3, w4, w5, x6)));
		Assert.Equal(0x9BA59883u, Emit(Accumulate(A64.Umsubl, x3, w4, w5, x6)));
		Assert.False(A64.Msub32.IsCommutative);
		Assert.False(A64.Msub64.IsZeroFlagModified);
		Assert.False(A64.Smsubl.IsCarryFlagModified);
	}
#else
	[Fact(Skip = "ARM64 extended multiply instructions are not available in this checkout.")]
	public void MultiplySubtract_EncodesBothWidthsAndLongVariants() { }
#endif

	[Fact]
	public void ExistingMultiplyForms_PreserveArchitecturalEncodings()
	{
		var regs = new PhysicalRegisters(false);
		var w3 = regs.Allocate32(CPURegister.R3);
		var w4 = regs.Allocate32(CPURegister.R4);
		var w5 = regs.Allocate32(CPURegister.R5);
		var w6 = regs.Allocate32(CPURegister.R6);
		var x3 = regs.Allocate64(CPURegister.R3);
		var x4 = regs.Allocate64(CPURegister.R4);
		var x5 = regs.Allocate64(CPURegister.R5);
		var x6 = regs.Allocate64(CPURegister.R6);
		Assert.Equal(0x1B057C83u, Emit(new Node(A64.Mul32, w3, w4, w5)));
		Assert.Equal(0x9B057C83u, Emit(new Node(A64.Mul64, x3, x4, x5)));
		Assert.Equal(0x1B051883u, Emit(Accumulate(A64.Mla32, w3, w4, w5, w6)));
		Assert.Equal(0x9B051883u, Emit(Accumulate(A64.Mla64, x3, x4, x5, x6)));
		Assert.Equal(0x9B257C83u, Emit(new Node(A64.Smull32, x3, w4, w5)));
		Assert.Equal(0x9BA57C83u, Emit(new Node(A64.Umull32, x3, w4, w5)));
		Assert.Equal(0x9B457C83u, Emit(new Node(A64.Smulh, x3, x4, x5)));
		Assert.Equal(0x9BC57C83u, Emit(new Node(A64.Umulh, x3, x4, x5)));
		Assert.Throws<CompilerException>(() => Emit(new Node(A64.Smulh, x3, x4, w5)));
		Assert.Throws<CompilerException>(() => Emit(new Node(A64.Umulh, regs.Allocate64(CPURegister.SP), x4, x5)));
		Assert.Equal(0x9B251883u, Emit(Accumulate(A64.Smaddl, x3, w4, w5, x6)));
		Assert.Equal(0x9BA51883u, Emit(Accumulate(A64.Umaddl, x3, w4, w5, x6)));
	}

#if ARM64_EXTENDED_MULTIPLY
	[Fact]
	public void HighProduct_EncodesSignedAndUnsigned()
	{
		var regs = new PhysicalRegisters(false);
		var x3 = regs.Allocate64(CPURegister.R3);
		var x4 = regs.Allocate64(CPURegister.R4);
		var x5 = regs.Allocate64(CPURegister.R5);
		Assert.Equal(0x9B457C83u, Emit(new Node(A64.Smulh, x3, x4, x5)));
		Assert.Equal(0x9BC57C83u, Emit(new Node(A64.Umulh, x3, x4, x5)));
		Assert.True(A64.Smulh.IsCommutative);
		Assert.True(A64.Umulh.IsCommutative);
		Assert.False(A64.Umulh.IsOverflowFlagModified);
	}

	[Fact]
	public void MultiplyInstructions_RejectInvalidWidthsAndRegisterClasses()
	{
		var regs = new PhysicalRegisters(false);
		var w3 = regs.Allocate32(CPURegister.R3);
		var w4 = regs.Allocate32(CPURegister.R4);
		var w5 = regs.Allocate32(CPURegister.R5);
		var w6 = regs.Allocate32(CPURegister.R6);
		var x3 = regs.Allocate64(CPURegister.R3);
		var x4 = regs.Allocate64(CPURegister.R4);
		var x5 = regs.Allocate64(CPURegister.R5);
		var x6 = regs.Allocate64(CPURegister.R6);
		var sp = regs.Allocate64(CPURegister.SP);
		var d4 = regs.AllocateR8(CPURegister.d4);
		Assert.Throws<CompilerException>(() => Emit(Accumulate(A64.Msub32, x3, w4, w5, w6)));
		Assert.Throws<CompilerException>(() => Emit(Accumulate(A64.Msub32, w3, x4, w5, w6)));
		Assert.Throws<CompilerException>(() => Emit(Accumulate(A64.Msub32, w3, w4, x5, w6)));
		Assert.Throws<CompilerException>(() => Emit(Accumulate(A64.Msub32, w3, w4, w5, x6)));
		Assert.Throws<CompilerException>(() => Emit(Accumulate(A64.Smsubl, x3, w4, w5, w6)));
		Assert.Throws<CompilerException>(() => Emit(Accumulate(A64.Umsubl, w3, w4, w5, x6)));
		Assert.Throws<CompilerException>(() => Emit(Accumulate(A64.Msub64, x3, x4, x5, sp)));
		Assert.Throws<CompilerException>(() => Emit(Accumulate(A64.Msub64, x3, d4, x5, x6)));
		Assert.Throws<CompilerException>(() => Emit(new Node(A64.Smulh, x3, x4, w5)));
		Assert.Throws<CompilerException>(() => Emit(new Node(A64.Umulh, sp, x4, x5)));
		Assert.Throws<CompilerException>(() => Emit(new Node(A64.Mul32, w3, w4, x5)));
		Assert.Throws<CompilerException>(() => Emit(new Node(A64.Mul64, w3, x4, x5)));
		Assert.Throws<CompilerException>(() => Emit(new Node(A64.Smull32, w3, w4, w5)));
		Assert.Throws<CompilerException>(() => Emit(Accumulate(A64.Umaddl, x3, x4, w5, x6)));
		Assert.Throws<CompilerException>(() => Emit(Accumulate(A64.Mla64, x3, x4, x5, w6)));
		var setFlags = Accumulate(A64.Msub32, w3, w4, w5, w6);
		setFlags.IsSetFlags = true;
		Assert.Throws<CompilerException>(() => Emit(setFlags));
		Assert.Throws<CompilerException>(() => Emit(new Node(A64.Smulh, x3, x4, x5) { IsSetFlags = true }));
	}
#else
	[Fact(Skip = "ARM64 extended multiply instructions are not available in this checkout.")]
	public void HighProduct_EncodesSignedAndUnsigned() { }

	[Fact(Skip = "ARM64 extended multiply instructions are not available in this checkout.")]
	public void MultiplyInstructions_RejectInvalidWidthsAndRegisterClasses() { }
#endif
}
