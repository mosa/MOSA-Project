// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.ARM32;
using Xunit;
using ARM32Instructions = Mosa.Compiler.ARM32.ARM32;

namespace Mosa.Compiler.ARM32.xUnit;

public sealed class Arm32ExclusiveAccessEncodingTests
{
	[Fact]
	public void ExclusiveAccessInstructionsMatchArchitectureEncodings()
	{
		var registers = new PhysicalRegisters(true);
		var address = registers.Allocate32(CPURegister.R1);
		var value = registers.Allocate32(CPURegister.R3);
		var status = registers.Allocate32(CPURegister.R2);

		var load = new Node(ARM32Instructions.Ldrex, value, address) { ConditionCode = ConditionCode.Always };
		var store = new Node(ARM32Instructions.Strex, status, address, value) { ConditionCode = ConditionCode.Always };

		Assert.Equal(0xE1913F9Fu, ArmEncodingTestHelper.EmitWord(load));
		Assert.Equal(0xE1812F93u, ArmEncodingTestHelper.EmitWord(store));
		Assert.Equal(0xF57FF01Fu, ArmEncodingTestHelper.EmitWord(new Node(ARM32Instructions.Clrex)));
		Assert.Equal(0xF57FF05Fu, ArmEncodingTestHelper.EmitWord(new Node(ARM32Instructions.Dmb)));
		Assert.Equal(0xE320F001u, ArmEncodingTestHelper.EmitWord(new Node(ARM32Instructions.Yield)));
	}

	[Fact]
	public void ExclusiveLoadHonorsConditionCode()
	{
		var registers = new PhysicalRegisters(true);
		var address = registers.Allocate32(CPURegister.R2);
		var value = registers.Allocate32(CPURegister.R1);
		var load = new Node(ARM32Instructions.Ldrex, value, address) { ConditionCode = ConditionCode.Equal };

		Assert.Equal(0x01921F9Fu, ArmEncodingTestHelper.EmitWord(load));
	}
}
