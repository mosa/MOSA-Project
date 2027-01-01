// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.MosaTypeSystem;
using Xunit;

namespace Mosa.Compiler.ARM32.xUnit;

public class ArchitectureMetadataTests
{
	[Fact]
	public void ParameterStore_ReportsFramePointerStoreOffset()
	{
		var registers = new PhysicalRegisters(true);
		var framePointer = registers.Allocate32(CPURegister.FP);
		var value = registers.Allocate32(CPURegister.R0);
		var offset = Operand.CreateConstant32(12);
		var node = new Node(ARM32.Str32, 3, 0)
		{
			Operand1 = framePointer,
			Operand2 = offset,
			Operand3 = value
		};

		var isParameterStore = new Architecture().IsParameterStore(node, out var parameter);

		Assert.True(isParameterStore);
		Assert.Same(offset, parameter);
	}

	[Fact]
	public void ParameterStore_RejectsNonFramePointerStore()
	{
		var registers = new PhysicalRegisters(true);
		var baseRegister = registers.Allocate32(CPURegister.R0);
		var value = registers.Allocate32(CPURegister.R1);
		var node = new Node(ARM32.Str32, 3, 0)
		{
			Operand1 = baseRegister,
			Operand2 = Operand.CreateConstant32(12),
			Operand3 = value
		};

		Assert.False(new Architecture().IsParameterStore(node, out var parameter));
		Assert.Null(parameter);
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void ParameterLoad_ReportsFramePointerLoadOffset(bool floatingPoint)
	{
		var registers = new PhysicalRegisters(true);
		var framePointer = registers.Allocate32(CPURegister.FP);
		var result = floatingPoint ? registers.AllocateR8(CPURegister.d0) : registers.Allocate32(CPURegister.R0);
		var offset = new Parameters(true).Allocate(PrimitiveType.Int32, ElementType.I4, "value", 16, 4);
		var node = new Node(floatingPoint ? ARM32.VLdr : ARM32.Ldr32, 2, 1)
		{
			Result = result,
			Operand1 = framePointer,
			Operand2 = offset
		};

		var isParameterLoad = new Architecture().IsParameterLoad(node, out var parameter);

		Assert.True(isParameterLoad);
		Assert.Same(offset, parameter);
	}

	[Fact]
	public void ParameterLoad_RejectsNonFramePointerLoad()
	{
		var registers = new PhysicalRegisters(true);
		var result = registers.Allocate32(CPURegister.R0);
		var baseRegister = registers.Allocate32(CPURegister.R1);
		var node = new Node(ARM32.Ldr32, 2, 1)
		{
			Result = result,
			Operand1 = baseRegister,
			Operand2 = Operand.CreateConstant32(16)
		};

		Assert.False(new Architecture().IsParameterLoad(node, out var parameter));
		Assert.Null(parameter);
	}

	[Fact]
	public void ParameterLoad_RejectsFrameLocalAndRegisterOffsets()
	{
		var registers = new PhysicalRegisters(true);
		var frame = registers.Allocate32(CPURegister.FP);
		var result = registers.Allocate32(CPURegister.R0);
		var local = new LocalStack(true).Allocate32();
		var offset = new VirtualRegisters(true).Allocate32();

		Assert.False(new Architecture().IsParameterLoad(new Node(ARM32.Ldr32, result, frame, local), out _));
		Assert.False(new Architecture().IsParameterLoad(new Node(ARM32.Ldr32, result, frame, offset), out _));
	}

	[Theory]
	[InlineData(0x102u, 0x80000000u)]
	[InlineData(0x2FFu, 0xF000000Fu)]
	public void ConstantMovLoad_DecodesRotatedImmediate(uint encoded, uint value)
	{
		var result = new VirtualRegisters(true).Allocate32();
		var node = new Node(ARM32.Mov, 1, 1)
		{
			Result = result,
			Operand1 = Operand.CreateConstant32(encoded)
		};

		var isConstantLoad = new Architecture().IsConstantIntegerLoad(node, out var constant);

		Assert.True(isConstantLoad);
		Assert.Equal(value, constant.ConstantUnsigned32);
	}

	[Fact]
	public void ConstantMovwLoad_ReportsImmediateValue()
	{
		var node = new Node(ARM32.Movw, 1, 1)
		{
			Result = new VirtualRegisters(true).Allocate32(),
			Operand1 = Operand.CreateConstant32(0xABCD)
		};

		var isConstantLoad = new Architecture().IsConstantIntegerLoad(node, out var constant);

		Assert.True(isConstantLoad);
		Assert.Equal(0xABCDu, constant.ConstantUnsigned32);
	}

	[Fact]
	public void ConstantMovLoad_RejectsUnencodableImmediate()
	{
		var node = new Node(ARM32.Mov, 1, 1)
		{
			Result = new VirtualRegisters(true).Allocate32(),
			Operand1 = Operand.CreateConstant32(0x1000)
		};

		Assert.False(new Architecture().IsConstantIntegerLoad(node, out var constant));
		Assert.Null(constant);
	}
}
