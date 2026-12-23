// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Xunit;
using A64 = Mosa.Compiler.ARM64.ARM64;

namespace Mosa.Compiler.ARM64.xUnit;

public sealed class Arm64StackPointerEncodingTests
{
	[Fact]
	public void ExtendedArithmetic_MatchesLlvmSpCapableEncodings()
	{
		var registers = new PhysicalRegisters(false);
		var x0 = registers.Allocate64(CPURegister.R0);
		var x1 = registers.Allocate64(CPURegister.R1);
		var x2 = registers.Allocate64(CPURegister.R2);
		var x16 = registers.Allocate64(CPURegister.R16);
		var fp = registers.Allocate64(CPURegister.FP);
		var sp = registers.Allocate64(CPURegister.SP);

		Assert.Equal(0x8B226020u, Emit(new Node(A64.AddExtended64, x0, x1, x2)));
		Assert.Equal(0xCB226020u, Emit(new Node(A64.SubExtended64, x0, x1, x2)));
		Assert.Equal(0x8B2263E0u, Emit(new Node(A64.AddExtended64, x0, sp, x2)));
		Assert.Equal(0x8B22603Fu, Emit(new Node(A64.AddExtended64, sp, x1, x2)));
		Assert.Equal(0x8B3063FFu, Emit(new Node(A64.AddExtended64, sp, sp, x16)));
		Assert.Equal(0xCB3063FFu, Emit(new Node(A64.SubExtended64, sp, sp, x16)));
		Assert.Equal(0x8B3063F0u, Emit(new Node(A64.AddExtended64, x16, sp, x16)));
		Assert.Equal(0xCB3063F0u, Emit(new Node(A64.SubExtended64, x16, sp, x16)));
	}

	[Fact]
	public void ImmediateAdd_MatchesLlvmFramePointerMoveEncodings()
	{
		var registers = new PhysicalRegisters(false);
		var fp = registers.Allocate64(CPURegister.FP);
		var sp = registers.Allocate64(CPURegister.SP);

		Assert.Equal(0x910003FDu, Emit(new Node(A64.Add64, fp, sp, Operand.Constant64_0)));
		Assert.Equal(0x910003BFu, Emit(new Node(A64.Add64, sp, fp, Operand.Constant64_0)));
	}

	private static uint Emit(Node node) => Arm64FloatingPointEncodingTests.EmitWord(node);
}
