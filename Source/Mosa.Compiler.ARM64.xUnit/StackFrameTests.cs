// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Reflection;
using System.Runtime.CompilerServices;
using Mosa.Compiler.ARM64.Transforms.Stack;
using Mosa.Compiler.Common.Exceptions;
using Xunit;
using A64 = Mosa.Compiler.ARM64.ARM64;

namespace Mosa.Compiler.ARM64.xUnit;

public sealed class StackFrameTests
{
	[Theory]
	[InlineData(0)]
	[InlineData(-16)]
	[InlineData(-4096)]
	[InlineData(-65536)]
	public void FrameSequence_PreservesFpLrAndUsesReservedScratch(int stackSize)
	{
		var transform = CreateTransform(stackSize);
		var block = new BasicBlocks().CreateBlock();
		var context = new Context(block.AfterFirst);
		context.SetInstruction(IR.Prologue);

		Prologue.Instance.Transform(context, transform);

		var node = block.AfterFirst;
		Assert.Same(A64.Sub64, node.Instruction);
		Assert.Equal(16u, node.Operand2.ConstantUnsigned64);
		node = node.Next;
		Assert.Same(A64.Stp64, node.Instruction);
		Assert.Same(transform.StackFrame, node.Operand3);
		Assert.Same(transform.LinkRegister, node.Operand4);
		node = node.Next;
		Assert.Same(A64.Add64, node.Instruction);
		Assert.Same(transform.StackFrame, node.Result);
		Assert.Same(transform.StackPointer, node.Operand1);
		Assert.Equal(0UL, node.Operand2.ConstantUnsigned64);
		if (stackSize != 0)
		{
			node = node.Next;
			Assert.Same(A64.Movw64, node.Instruction);
			Assert.Same(CPURegister.R16, node.Result.Register);
			while (node.Instruction != A64.SubExtended64)
			{
				Assert.Same(CPURegister.R16, node.Result.Register);
				node = node.Next;
			}
			Assert.Same(transform.StackPointer, node.Result);
			Assert.Same(CPURegister.R16, node.Operand2.Register);
		}

		var epilogue = new BasicBlocks().CreateBlock();
		var epilogueContext = new Context(epilogue.AfterFirst);
		epilogueContext.SetInstruction(IR.Epilogue);
		Epilogue.Instance.Transform(epilogueContext, transform);
		var restore = epilogue.AfterFirst;
		while (restore.IsEmpty)
			restore = restore.Next;
		Assert.Same(A64.Add64, restore.Instruction);
		Assert.Same(transform.StackPointer, restore.Result);
		Assert.Same(transform.StackFrame, restore.Operand1);
		Assert.Equal(0UL, restore.Operand2.ConstantUnsigned64);
		Assert.Equal(0x910003BFu, FloatingPointEncodingTests.EmitWord(restore));
		restore = restore.Next;
		Assert.Same(A64.Ldp64, restore.Instruction);
		Assert.Same(transform.StackFrame, restore.Result);
		Assert.Same(transform.LinkRegister, restore.Result2);
		Assert.Same(transform.StackPointer, restore.Operand1);
		Assert.Equal(0UL, restore.Operand2.ConstantUnsigned64);
		Assert.Same(A64.Add64, restore.Next.Instruction);
		Assert.Equal(16UL, restore.Next.Operand2.ConstantUnsigned64);
		Assert.Same(A64.Ret, restore.Next.Next.Instruction);
	}

	[Fact]
	public void InvalidFrameSize_IsRejected()
	{
		var block = new BasicBlocks().CreateBlock();
		var context = new Context(block.AfterFirst);
		context.SetInstruction(IR.Prologue);
		Assert.Throws<CompilerException>(() => Prologue.Instance.Transform(context, CreateTransform(4)));
		Assert.Throws<CompilerException>(() => Prologue.Instance.Transform(context, CreateTransform(-8)));
	}

	[Fact]
	public void ArchitectureReservesIntegerScratchAndNativeFrameLayout()
	{
		var architecture = new Architecture();
		Assert.Same(CPURegister.R16, architecture.IntegerScratchRegister);
		Assert.Equal(16, architecture.OffsetOfFirstParameter);
		Assert.Equal(8u, architecture.NativePointerSize);
	}

	private static Transform CreateTransform(int stackSize)
	{
		var compiler = (Mosa.Compiler.Framework.Compiler)RuntimeHelpers.GetUninitializedObject(typeof(Mosa.Compiler.Framework.Compiler));
		SetProperty(compiler, "Architecture", new Architecture());
		var method = (MethodCompiler)RuntimeHelpers.GetUninitializedObject(typeof(MethodCompiler));
		method.StackSize = stackSize;
		method.IsStackFrameRequired = true;
		method.IsLocalStackFinalized = true;
		var registers = new PhysicalRegisters(false);
		SetProperty(method, "PhysicalRegisters", registers);
		SetProperty(method, "StackFrame", registers.Allocate64(CPURegister.FP));
		SetProperty(method, "StackPointer", registers.Allocate64(CPURegister.SP));
		SetProperty(method, "LinkRegister", registers.Allocate64(CPURegister.LR));
		var transform = new Transform();
		SetProperty(transform, "Compiler", compiler);
		SetProperty(transform, "MethodCompiler", method);
		SetProperty(transform, "PhysicalRegisters", registers);
		return transform;
	}

	private static void SetProperty(object instance, string name, object value)
	{
		instance.GetType().GetField($"<{name}>k__BackingField", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(instance, value);
	}
}
