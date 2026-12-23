// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Reflection;
using System.Runtime.CompilerServices;
using Mosa.Compiler.ARM64.Stages;
using Mosa.Compiler.Common.Exceptions;
using Xunit;
using A64 = Mosa.Compiler.ARM64.ARM64;

namespace Mosa.Compiler.ARM64.xUnit;

public sealed class Arm64StackOffsetFixupTests
{
	[Fact]
	public void ConstantLanes_UseLowSixteenBitsOfEachSignedOffsetLane()
	{
		var blocks = new BasicBlocks();
		var block = blocks.CreateBlock();
		var stack = new LocalStack(false);
		var slot = stack.Allocate64();
		slot.Offset = -0x12345;
		SetResolved(slot);
		var registers = new PhysicalRegisters(false);
		var value = registers.Allocate64(CPURegister.R0);
		var context = new Context(block.AfterFirst);
		context.SetInstruction(A64.Movw64, value, slot);
		var low = context.Node;
		context.AppendInstruction(A64.Movt64, value, value, slot);
		var high = context.Node;
		context.AppendInstruction(A64.Movt64Lsl32, value, value, slot);
		var higher = context.Node;
		context.AppendInstruction(A64.Movt64Lsl48, value, value, slot);
		var highest = context.Node;

		RunFixup(blocks);

		Assert.Equal(0xDCBBu, low.Operand1.ConstantUnsigned32);
		Assert.Equal(0xFFFEu, high.Operand2.ConstantUnsigned32);
		Assert.Equal(0xFFFFu, higher.Operand2.ConstantUnsigned32);
		Assert.Equal(0xFFFFu, highest.Operand2.ConstantUnsigned32);
	}

	[Fact]
	public void EncodableNegativeMemoryOffset_RemainsSigned()
	{
		var blocks = new BasicBlocks();
		var block = blocks.CreateBlock();
		var stack = new LocalStack(false);
		var slot = stack.Allocate64();
		slot.Offset = -8;
		SetResolved(slot);
		var registers = new PhysicalRegisters(false);
		var frame = registers.Allocate64(CPURegister.FP);
		var value = registers.Allocate64(CPURegister.R0);
		var context = new Context(block.AfterFirst);
		context.SetInstruction(A64.Str64, null, frame, slot, value);
		var store = context.Node;

		RunFixup(blocks);

		Assert.Same(frame, store.Operand1);
		Assert.Same(slot, store.Operand2);
		Assert.Equal(-8L, store.Operand2.ConstantSigned64);
	}

	[Fact]
	public void LargeMemoryOffset_UsesReservedScratchAddress()
	{
		var blocks = new BasicBlocks();
		var block = blocks.CreateBlock();
		var slot = CreateSlot(-0x12345);
		var registers = new PhysicalRegisters(false);
		var frame = registers.Allocate64(CPURegister.FP);
		var value = registers.Allocate64(CPURegister.R0);
		var context = new Context(block.AfterFirst);
		context.SetInstruction(A64.Str64, null, frame, slot, value);
		var store = context.Node;

		RunFixup(blocks);

		Assert.Same(CPURegister.R16, store.Operand1.Register);
		Assert.Equal(0UL, store.Operand2.ConstantUnsigned64);
		var add = store.Previous;
		Assert.Same(A64.AddExtended64, add.Instruction);
		Assert.Same(frame, add.Operand1);
		Assert.Same(store.Operand1.Register, add.Result.Register);
		Assert.Same(add.Result.Register, add.Operand2.Register);
		var lanes = new[] { A64.Movt64Lsl48, A64.Movt64Lsl32, A64.Movt64, A64.Movw64 };
		var node = add.Previous;
		foreach (var lane in lanes)
		{
			Assert.Same(lane, node.Instruction);
			Assert.Same(CPURegister.R16, node.Result.Register);
			node = node.Previous;
		}
	}

	[Fact]
	public void LargeParameterOffset_UsesScratchAndRetainsParameterIdentity()
	{
		var blocks = new BasicBlocks();
		var block = blocks.CreateBlock();
		var parameter = new Parameters(false).Allocate(PrimitiveType.Int64, ElementType.I8, "last", 32768, 8);
		var registers = new PhysicalRegisters(false);
		var frame = registers.Allocate64(CPURegister.FP);
		var result = registers.Allocate64(CPURegister.R0);
		var context = new Context(block.AfterFirst);
		context.SetInstruction(A64.Ldr64, result, frame, parameter);
		var load = context.Node;

		RunFixup(blocks);

		Assert.Same(CPURegister.R16, load.Operand1.Register);
		Assert.Equal(0UL, load.Operand2.ConstantUnsigned64);
		var address = load.Previous;
		Assert.Same(A64.AddExtended64, address.Instruction);
	}

	[Fact]
	public void LargeMemoryOffset_RejectsScratchConflict()
	{
		var blocks = new BasicBlocks();
		var block = blocks.CreateBlock();
		var slot = CreateSlot(-0x12345);
		var registers = new PhysicalRegisters(false);
		var frame = registers.Allocate64(CPURegister.FP);
		var value = registers.Allocate64(CPURegister.R16);
		var context = new Context(block.AfterFirst);
		context.SetInstruction(A64.Str64, null, frame, slot, value);

		var exception = Assert.Throws<TargetInvocationException>(() => RunFixup(blocks));
		Assert.IsType<CompilerException>(exception.InnerException);
	}

	private static Operand CreateSlot(long offset)
	{
		var slot = new LocalStack(false).Allocate64();
		slot.Offset = offset;
		SetResolved(slot);
		return slot;
	}

	private static void RunFixup(BasicBlocks blocks)
	{
		var method = (MethodCompiler)RuntimeHelpers.GetUninitializedObject(typeof(MethodCompiler));
		var registers = new PhysicalRegisters(false);
		SetProperty(method, "Architecture", new Architecture());
		SetProperty(method, "PhysicalRegisters", registers);
		var stage = new StackOffsetFixupStage();
		typeof(BaseMethodCompilerStage).GetProperty("MethodCompiler", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(stage, method);
		typeof(BaseMethodCompilerStage).GetProperty("BasicBlocks", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(stage, blocks);
		typeof(StackOffsetFixupStage).GetMethod("Run", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(stage, null);
	}

	private static void SetProperty(object instance, string name, object value)
	{
		instance.GetType().GetField($"<{name}>k__BackingField", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(instance, value);
	}

	private static void SetResolved(Operand operand)
	{
		typeof(Operand).GetProperty(nameof(Operand.IsResolved)).SetValue(operand, true);
	}

}
