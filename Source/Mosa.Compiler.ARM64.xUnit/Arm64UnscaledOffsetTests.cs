// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.ARM64;
using Mosa.Compiler.Common.Exceptions;
using Xunit;
using A64 = Mosa.Compiler.ARM64.ARM64;

namespace Mosa.Compiler.ARM64.xUnit;

public class Arm64UnscaledOffsetTests
{
	private static uint Emit(Node node) => Arm64FloatingPointEncodingTests.EmitWord(node);

	[Fact]
	public void SignedInt32Offsets_EncodeLikeSignedInt64Offsets()
	{
		var regs = new PhysicalRegisters(false);
		var baseRegister = regs.Allocate64(CPURegister.R4);
		var w3 = regs.Allocate32(CPURegister.R3);
		var x3 = regs.Allocate64(CPURegister.R3);
		var s3 = regs.AllocateR4(CPURegister.d3);
		var d3 = regs.AllocateR8(CPURegister.d3);
		Assert.Equal(0xB8500083u, Emit(new Node(A64.Ldr32, w3, baseRegister, Operand.CreateConstant32(-256))));
		Assert.Equal(0xF81FF083u, Emit(new Node(A64.Str64) { Operand1 = baseRegister, Operand2 = Operand.CreateConstant32(-1), Operand3 = x3 }));
		Assert.Equal(0xBC500083u, Emit(new Node(A64.FLdr32, s3, baseRegister, Operand.CreateConstant32(-256))));
		Assert.Equal(0xFC1FF083u, Emit(new Node(A64.FStr64) { Operand1 = baseRegister, Operand2 = Operand.CreateConstant32(-1), Operand3 = d3 }));
		Assert.Equal(Emit(new Node(A64.FLdr32, s3, baseRegister, Operand.CreateConstant64(-256L))), Emit(new Node(A64.FLdr32, s3, baseRegister, Operand.CreateConstant32(-256))));
	}

	[Fact]
	public void UnscaledOffsets_RejectOutOfRangeAndNonIntegerConstants()
	{
		var regs = new PhysicalRegisters(false);
		var baseRegister = regs.Allocate64(CPURegister.R4);
		var s3 = regs.AllocateR4(CPURegister.d3);
		Assert.Throws<CompilerException>(() => Emit(new Node(A64.FLdr32, s3, baseRegister, Operand.CreateConstant32(-257))));
		Assert.Throws<CompilerException>(() => Emit(new Node(A64.FLdr32, s3, baseRegister, Operand.CreateConstant64(-257L))));
		Assert.Throws<CompilerException>(() => Emit(new Node(A64.FLdr32, s3, baseRegister, Operand.CreateConstantR4(1f))));
	}
}
