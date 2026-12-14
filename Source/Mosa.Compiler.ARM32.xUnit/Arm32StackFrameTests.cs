// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Numerics;
using System.Reflection;
using System.Runtime.CompilerServices;
using Mosa.Compiler.ARM32;
using Mosa.Compiler.ARM32.Transforms.Stack;
using Mosa.Compiler.Common.Exceptions;
using Xunit;
using A32 = Mosa.Compiler.ARM32.ARM32;
using Arm64FloatingPointEncodingTests = Mosa.Compiler.ARM32.xUnit.ArmEncodingTestHelper;

namespace Mosa.Compiler.ARM32.xUnit;

public class Arm32StackFrameTests
{
	private static void SetProperty(object instance, string name, object value)
	{
		instance.GetType().GetField($"<{name}>k__BackingField", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(instance, value);
	}

	private static Transform CreateTransform(int stackSize)
	{
		var compiler = (Mosa.Compiler.Framework.Compiler)RuntimeHelpers.GetUninitializedObject(typeof(Mosa.Compiler.Framework.Compiler));
		SetProperty(compiler, "Architecture", new Architecture());
		var method = (MethodCompiler)RuntimeHelpers.GetUninitializedObject(typeof(MethodCompiler));
		method.StackSize = stackSize;
		method.IsStackFrameRequired = true;
		method.IsLocalStackFinalized = true;
		var registers = new PhysicalRegisters(true);
		SetProperty(method, "StackFrame", registers.Allocate32(CPURegister.FP));
		SetProperty(method, "StackPointer", registers.Allocate32(CPURegister.SP));
		var transform = new Transform();
		SetProperty(transform, "Compiler", compiler);
		SetProperty(transform, "MethodCompiler", method);
		return transform;
	}

	[Theory]
	[InlineData(0)]
	[InlineData(-8)]
	[InlineData(-4096)]
	[InlineData(-65537)]
	[InlineData(-305419896)]
	[InlineData(int.MinValue)]
	public void FrameSequence_SavesCorrectRegistersAndRestoresOriginalStack(int stackSize)
	{
		var transform = CreateTransform(stackSize);
		var prologue = new BasicBlocks().CreateBlock();
		var prologueContext = new Context(prologue.AfterFirst);
		prologueContext.SetInstruction(IR.Prologue);
		Prologue.Instance.Transform(prologueContext, transform);
		var node = prologue.AfterFirst;
		Assert.Same(A32.Push, node.Instruction);
		Assert.Equal(0x4800u, node.Operand1.ConstantUnsigned32);
		Assert.Equal(0xE92D4800u, Arm64FloatingPointEncodingTests.EmitWord(node));
		node = node.Next;
		Assert.Same(A32.Mov, node.Instruction);
		Assert.Same(transform.StackFrame, node.Result);
		Assert.Same(transform.StackPointer, node.Operand1);
		uint total = 0;
		for (node = node.Next; !node.IsBlockEndInstruction; node = node.Next)
		{
			Assert.Same(A32.Sub, node.Instruction);
			Assert.Same(transform.StackPointer, node.Result);
			Assert.Same(transform.StackPointer, node.Operand1);
			Assert.False(node.IsSetFlags);
			var word = Arm64FloatingPointEncodingTests.EmitWord(node);
			var encoded = word & 0xFFF;
			total += BitOperations.RotateRight(encoded & 0xFF, (int)((encoded >> 8) * 2));
		}
		Assert.Equal((uint)-(long)stackSize, total);

		var epilogue = new BasicBlocks().CreateBlock();
		var epilogueContext = new Context(epilogue.AfterFirst);
		epilogueContext.SetInstruction(IR.Epilogue);
		Epilogue.Instance.Transform(epilogueContext, transform);
		var restore = epilogue.AfterFirst.Next;
		Assert.Same(A32.Mov, restore.Instruction);
		Assert.Same(transform.StackPointer, restore.Result);
		Assert.Same(transform.StackFrame, restore.Operand1);
		Assert.Equal(0xE1A0D00Bu, Arm64FloatingPointEncodingTests.EmitWord(restore));
		var pop = restore.Next;
		Assert.Same(A32.Pop, pop.Instruction);
		Assert.Equal(0x8800u, pop.Operand1.ConstantUnsigned32);
		Assert.Equal(0xE8BD8800u, Arm64FloatingPointEncodingTests.EmitWord(pop));
	}

	[Fact]
	public void PositiveStackSize_IsRejected()
	{
		var block = new BasicBlocks().CreateBlock();
		var context = new Context(block.AfterFirst);
		context.SetInstruction(IR.Prologue);
		Assert.Throws<CompilerException>(() => Prologue.Instance.Transform(context, CreateTransform(4)));
	}
}
