// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Reflection;
using System.Runtime.CompilerServices;
using Mosa.Compiler.ARM32.Stages;
using Mosa.Compiler.Common.Exceptions;
using Xunit;
using A32 = Mosa.Compiler.ARM32.ARM32;

namespace Mosa.Compiler.ARM32.xUnit;

public class StackOffsetFixupTests
{
	[Theory]
	[InlineData(0, -4, 0xE55B1004u)]
	[InlineData(0, 4, 0xE5DB1004u)]
	[InlineData(1, -4, 0xE15B10B4u)]
	[InlineData(1, 4, 0xE1DB10B4u)]
	[InlineData(2, -4, 0xE54B1004u)]
	[InlineData(3, -4, 0xE14B10B4u)]
	public void FixupEncodesSignedLocalOffsets(int kind, int offset, uint expected)
	{
		var blocks = new BasicBlocks();
		var block = blocks.CreateBlock();
		var context = new Context(block.AfterFirst);
		var registers = new PhysicalRegisters(true);
		var frame = registers.Allocate32(CPURegister.FP);
		var value = registers.Allocate32(CPURegister.R1);
		var slot = new LocalStack(true).Allocate32();
		slot.Offset = offset;
		typeof(Operand).GetProperty(nameof(Operand.IsResolved)).SetValue(slot, true);

		switch (kind)
		{
			case 0: context.SetInstruction(A32.Ldr8, value, frame, slot); break;
			case 1: context.SetInstruction(A32.Ldr16, value, frame, slot); break;
			case 2: context.SetInstruction(A32.Str8, null, frame, slot, value); break;
			case 3: context.SetInstruction(A32.Str16, null, frame, slot, value); break;
		}

		context.Node.IsMarked = true;
		Run(blocks);

		Assert.True(context.Node.IsMarked);
		Assert.Equal(expected, EncodingTestHelper.EmitWord(context.Node));
	}

	[Theory]
	[InlineData(-344, false, 344u, 0u)]
	[InlineData(0x12345, true, 0x2345u, 1u)]
	public void LargeHalfwordOffset_UsesReservedScratchAddress(int stackOffset, bool upDirection, uint low, uint high)
	{
		var blocks = new BasicBlocks();
		var context = new Context(blocks.CreateBlock().AfterFirst);
		var registers = new PhysicalRegisters(true);
		var frame = registers.Allocate32(CPURegister.FP);
		var slot = new LocalStack(true).Allocate32();
		slot.Offset = stackOffset;
		typeof(Operand).GetProperty(nameof(Operand.IsResolved)).SetValue(slot, true);
		context.SetInstruction(A32.Ldr16, registers.Allocate32(CPURegister.R1), frame, slot);
		var load = context.Node;

		Run(blocks);

		Assert.Same(CPURegister.R12, load.Operand1.Register);
		Assert.Equal(0u, load.Operand2.ConstantUnsigned32);
		var address = load.Previous;
		Assert.Same(upDirection ? A32.Add : A32.Sub, address.Instruction);
		Assert.Same(frame, address.Operand1);
		Assert.Same(CPURegister.R12, address.Result.Register);
		Assert.Same(CPURegister.R12, address.Operand2.Register);
		var move = address.Previous;
		if (high != 0)
		{
			Assert.Same(A32.Movt, move.Instruction);
			Assert.Equal(high, move.Operand2.ConstantUnsigned32);
			move = move.Previous;
		}
		Assert.Same(A32.Movw, move.Instruction);
		Assert.Equal(low, move.Operand1.ConstantUnsigned32);
	}

	[Fact]
	public void LargeOffset_RejectsScratchConflict()
	{
		var blocks = new BasicBlocks();
		var context = new Context(blocks.CreateBlock().AfterFirst);
		var registers = new PhysicalRegisters(true);
		var slot = new LocalStack(true).Allocate32();
		slot.Offset = -344;
		typeof(Operand).GetProperty(nameof(Operand.IsResolved)).SetValue(slot, true);
		context.SetInstruction(A32.Str16, null, registers.Allocate32(CPURegister.FP), slot, registers.Allocate32(CPURegister.R12));

		var error = Assert.Throws<TargetInvocationException>(() => Run(blocks));
		Assert.IsType<CompilerException>(error.InnerException);
	}

	private static void Run(BasicBlocks blocks)
	{
		var method = (MethodCompiler)RuntimeHelpers.GetUninitializedObject(typeof(MethodCompiler));
		SetProperty(method, "Architecture", new Architecture());
		SetProperty(method, "PhysicalRegisters", new PhysicalRegisters(true));
		var stage = new StackOffsetFixupStage();
		typeof(BaseMethodCompilerStage).GetProperty("MethodCompiler", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(stage, method);
		typeof(BaseMethodCompilerStage).GetProperty("BasicBlocks", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(stage, blocks);
		typeof(StackOffsetFixupStage).GetMethod("Run", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(stage, null);
	}

	private static void SetProperty(object instance, string name, object value)
	{
		instance.GetType().GetField($"<{name}>k__BackingField", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(instance, value);
	}
}
