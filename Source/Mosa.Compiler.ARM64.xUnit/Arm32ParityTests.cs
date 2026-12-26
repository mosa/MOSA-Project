// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Reflection;
using Mosa.Compiler.ARM64;
using Mosa.Compiler.ARM64.Transforms.BaseIR;
using Xunit;
using A64 = Mosa.Compiler.ARM64.ARM64;

namespace Mosa.Compiler.ARM64.xUnit;

public class Arm32ParityTests
{
	[Fact]
	public void NoncommutativeInstructionsDoNotAdvertiseOperandReordering()
	{
		var instructions = new[]
		{
			A64.Sub32, A64.Sub64, A64.Cmp32, A64.Cmp64,
			A64.FSub32, A64.FSub64, A64.FDiv32, A64.FDiv64, A64.FCmp32, A64.FCmp64
		};

		Assert.All(instructions, instruction => Assert.False(instruction.IsCommutative));
		Assert.True(A64.Add64.IsCommutative);
		Assert.True(A64.Mul64.IsCommutative);
	}

	[Theory]
	[InlineData(0, 0xD340FC20u, 0x9340FC20u, 0x93C10020u)]
	[InlineData(1, 0xD341FC20u, 0x9341FC20u, 0x93C10420u)]
	[InlineData(31, 0xD35FFC20u, 0x935FFC20u, 0x93C17C20u)]
	[InlineData(32, 0xD360FC20u, 0x9360FC20u, 0x93C18020u)]
	[InlineData(63, 0xD37FFC20u, 0x937FFC20u, 0x93C1FC20u)]
	public void ImmediateRightShiftsEncodeAllBoundaryCounts(int amount, uint logical, uint arithmetic, uint rotate)
	{
		var registers = new PhysicalRegisters(false);
		var result = registers.Allocate64(CPURegister.R0);
		var value = registers.Allocate64(CPURegister.R1);
		var count = Operand.CreateConstant32(amount);

		Assert.Equal(logical, FloatingPointEncodingTests.EmitWord(new Node(A64.Lsr64, result, value, count)));
		Assert.Equal(arithmetic, FloatingPointEncodingTests.EmitWord(new Node(A64.Asr64, result, value, count)));
		Assert.Equal(rotate, FloatingPointEncodingTests.EmitWord(new Node(A64.Ror64, result, value, count)));
	}

	[Theory]
	[InlineData(0, 0x53007C20u, 0x13007C20u, 0x13810020u)]
	[InlineData(1, 0x53017C20u, 0x13017C20u, 0x13810420u)]
	[InlineData(31, 0x531F7C20u, 0x131F7C20u, 0x13817C20u)]
	public void Immediate32BitRightShiftsEncodeBoundaryCounts(int amount, uint logical, uint arithmetic, uint rotate)
	{
		var registers = new PhysicalRegisters(false);
		var result = registers.Allocate32(CPURegister.R0);
		var value = registers.Allocate32(CPURegister.R1);
		var count = Operand.CreateConstant32(amount);

		Assert.Equal(logical, FloatingPointEncodingTests.EmitWord(new Node(A64.Lsr32, result, value, count)));
		Assert.Equal(arithmetic, FloatingPointEncodingTests.EmitWord(new Node(A64.Asr32, result, value, count)));
		Assert.Equal(rotate, FloatingPointEncodingTests.EmitWord(new Node(A64.Ror32, result, value, count)));
	}

	[Fact]
	public void VariableRightShiftDefinesTheResultWithRegisterCount()
	{
		var registers = new VirtualRegisters(false);
		var result = registers.Allocate64();
		var value = registers.Allocate64();
		var count = registers.Allocate32();
		var context = new Context(new BasicBlocks().CreateBlock().AfterFirst);
		var transform = new Transform();
		context.SetInstruction(IR.ShiftRight64, result, value, count);
		typeof(Transform).GetProperty(nameof(Transform.VirtualRegisters)).SetValue(transform, registers);

		ShiftRight64.Instance.Transform(context, transform);

		Assert.Same(A64.Lsr64, context.Instruction);
		Assert.Same(result, context.Result);
		Assert.Same(value, context.Operand1);
		Assert.Same(count, context.Operand2);
		var physical = new PhysicalRegisters(false);
		var node = new Node(A64.Lsr64, physical.Allocate64(CPURegister.R0), physical.Allocate64(CPURegister.R1), physical.Allocate32(CPURegister.R2));
		Assert.Equal(0x9AC22420u, FloatingPointEncodingTests.EmitWord(node));
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void FSqrtIntrinsicDispatchesToMatchingInstruction(bool wide)
	{
		var registers = new VirtualRegisters(false);
		var result = wide ? registers.AllocateR8() : registers.AllocateR4();
		var value = wide ? registers.AllocateR8() : registers.AllocateR4();
		var context = new Context(new BasicBlocks().CreateBlock().AfterFirst);
		context.SetInstruction(IR.IntrinsicMethodCall, result, value);

		Invoke(wide ? "FSqrt64" : "FSqrt32", context, new Transform());

		Assert.Same(wide ? A64.FSqrt64 : A64.FSqrt32, context.Instruction);
		Assert.Same(result, context.Result);
		Assert.Same(value, context.Operand1);
	}

	[Fact]
	public void DaifIntrinsicsUseFullWidthSystemRegisterInstructions()
	{
		var registers = new VirtualRegisters(false);
		var result = registers.Allocate64();
		var value = registers.Allocate64();
		var transform = new Transform();
		typeof(Transform).GetProperty(nameof(Transform.VirtualRegisters)).SetValue(transform, registers);
		var context = new Context(new BasicBlocks().CreateBlock().AfterFirst);
		context.SetInstruction(IR.IntrinsicMethodCall, result);

		Invoke("MrsDaif", context, transform);
		Assert.Same(A64.MrsDaif, context.Instruction);
		Assert.Same(result, context.Result);

		context.SetInstruction(IR.IntrinsicMethodCall, null, value);
		Invoke("MsrDaif", context, transform);
		Assert.Same(A64.MsrDaif, context.Instruction);
		Assert.Same(A64.Mov64, context.Node.Previous.Instruction);
		Assert.Same(value, context.Node.Previous.Operand1);
		Assert.Same(context.Node.Previous.Result, context.Operand1);
	}

	private static void Invoke(string name, Context context, Transform transform)
	{
		var type = typeof(A64).Assembly.GetType("Mosa.Compiler.ARM64.Intrinsic.IntrinsicMethods");
		var handler = type.GetMethod(name, BindingFlags.NonPublic | BindingFlags.Static);
		var attribute = handler.GetCustomAttribute<IntrinsicMethodAttribute>();

		Assert.Equal("Mosa.Compiler.ARM64.Intrinsic::" + name, attribute.Target);
		handler.Invoke(null, [context, transform]);
	}
}
