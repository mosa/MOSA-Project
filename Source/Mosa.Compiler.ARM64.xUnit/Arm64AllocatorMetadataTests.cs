// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.MosaTypeSystem;
using Xunit;
using A64 = Mosa.Compiler.ARM64.ARM64;

namespace Mosa.Compiler.ARM64.xUnit;

public sealed class Arm64AllocatorMetadataTests
{
	[Fact]
	public void ParameterLoadAndStore_ReturnOriginalParameterOperand()
	{
		var architecture = new Architecture();
		var registers = new PhysicalRegisters(false);
		var frame = registers.Allocate64(CPURegister.FP);
		var result = registers.Allocate64(CPURegister.R0);
		var value = registers.Allocate64(CPURegister.R1);
		var parameter = new Parameters(false).Allocate(PrimitiveType.Int64, ElementType.I8, "value", 16, 8);
		var load = new Node(A64.Ldr64, result, frame, parameter);
		var store = new Node(A64.Str64) { Operand1 = frame, Operand2 = parameter, Operand3 = value };

		Assert.True(architecture.IsParameterLoad(load, out var loadOperand));
		Assert.Same(parameter, loadOperand);
		Assert.True(architecture.IsParameterStore(store, out var storeOperand));
		Assert.Same(parameter, storeOperand);
	}

	[Fact]
	public void LocalFrameAccess_IsNotParameterAccess()
	{
		var architecture = new Architecture();
		var registers = new PhysicalRegisters(false);
		var frame = registers.Allocate64(CPURegister.FP);
		var result = registers.Allocate64(CPURegister.R0);
		var value = registers.Allocate64(CPURegister.R1);
		var local = new LocalStack(false).Allocate64();
		local.Offset = -8;
		SetResolved(local);
		var load = new Node(A64.Ldr64, result, frame, local);
		var store = new Node(A64.Str64) { Operand1 = frame, Operand2 = local, Operand3 = value };

		Assert.False(architecture.IsParameterLoad(load, out _));
		Assert.False(architecture.IsParameterStore(store, out _));
	}

	[Fact]
	public void ConstantIntegerMove_IsRematerializable()
	{
		var architecture = new Architecture();
		var registers = new PhysicalRegisters(false);
		var result = registers.Allocate64(CPURegister.R0);
		var constant = Operand.CreateConstant64(0x12345678);
		var move = new Node(A64.Mov64, result, constant);
		var registerMove = new Node(A64.Mov64, result, registers.Allocate64(CPURegister.R1));

		Assert.True(architecture.IsConstantIntegerLoad(move, out var operand));
		Assert.Same(constant, operand);
		Assert.False(architecture.IsConstantIntegerLoad(registerMove, out _));
	}

	private static void SetResolved(Operand operand)
	{
		typeof(Operand).GetProperty(nameof(Operand.IsResolved)).SetValue(operand, true);
	}
}
