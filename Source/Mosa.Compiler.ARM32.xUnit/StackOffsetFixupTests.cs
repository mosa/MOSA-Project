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

	[Fact]
	public void HalfwordOffsetOutsideEncodingRangeIsRejected()
	{
		var blocks = new BasicBlocks();
		var context = new Context(blocks.CreateBlock().AfterFirst);
		var registers = new PhysicalRegisters(true);
		var slot = new LocalStack(true).Allocate32();
		slot.Offset = -256;
		typeof(Operand).GetProperty(nameof(Operand.IsResolved)).SetValue(slot, true);
		context.SetInstruction(A32.Ldr16, registers.Allocate32(CPURegister.R1), registers.Allocate32(CPURegister.FP), slot);

		var error = Assert.Throws<TargetInvocationException>(() => Run(blocks));
		Assert.IsType<CompilerException>(error.InnerException);
	}

	private static void Run(BasicBlocks blocks)
	{
		var method = (MethodCompiler)RuntimeHelpers.GetUninitializedObject(typeof(MethodCompiler));
		var stage = new StackOffsetFixupStage();
		typeof(BaseMethodCompilerStage).GetProperty("MethodCompiler", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(stage, method);
		typeof(BaseMethodCompilerStage).GetProperty("BasicBlocks", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(stage, blocks);
		typeof(StackOffsetFixupStage).GetMethod("Run", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(stage, null);
	}
}
