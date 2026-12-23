// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Reflection;
using System.Runtime.CompilerServices;
using Mosa.Compiler.Framework.Stages;
using Xunit;
using A64 = Mosa.Compiler.ARM64.ARM64;

namespace Mosa.Compiler.ARM64.xUnit;

public sealed class Arm64ZeroStackReferenceTests
{
	[Fact]
	public void NegativeFrameOffset_UsesXzrStore()
	{
		var registers = new PhysicalRegisters(false);
		var frame = registers.Allocate64(CPURegister.FP);
		var context = CreateContext();

		new Architecture().InsertZeroStackReference(context, frame, -8);

		var store = context.Node;
		Assert.Same(A64.Str64, store.Instruction);
		Assert.Same(frame, store.Operand1);
		Assert.Equal(-8L, store.Operand2.ConstantSigned64);
		Assert.Same(CPURegister.ZERO, store.Operand3.Register);
		Assert.Equal(0xF81F83BFu, Emit(store));
	}

	[Fact]
	public void NegativeStackPointerOffset_UsesXzrStore()
	{
		var registers = new PhysicalRegisters(false);
		var stackPointer = registers.Allocate64(CPURegister.SP);
		var context = CreateContext();

		new Architecture().InsertZeroStackReference(context, stackPointer, -8);

		Assert.Equal(0xF81F83FFu, Emit(context.Node));
	}

	[Theory]
	[InlineData(0, 0xF90003BF)]
	[InlineData(32760, 0xF93FFFBF)]
	public void DirectOffsets_UseSingleStore(int offset, uint expected)
	{
		var registers = new PhysicalRegisters(false);
		var frame = registers.Allocate64(CPURegister.FP);
		var context = CreateContext();

		new Architecture().InsertZeroStackReference(context, frame, offset);

		Assert.Same(A64.Str64, context.Node.Instruction);
		Assert.True(context.Node.Next.IsBlockEndInstruction);
		Assert.Equal(expected, Emit(context.Node));
	}

	[Fact]
	public void LargeOffset_UsesReservedScratchWithoutVirtualRegisters()
	{
		var registers = new PhysicalRegisters(false);
		var frame = registers.Allocate64(CPURegister.FP);
		var context = CreateContext();

		new Architecture().InsertZeroStackReference(context, frame, 32768);

		var store = context.Node;
		var address = store.Previous;
		var high = address.Previous;
		var higher = high.Previous;
		var low = higher.Previous;
		var move = low.Previous;
		Assert.Same(A64.Movw64, move.Instruction);
		Assert.Same(CPURegister.R16, move.Result.Register);
		Assert.Equal(0xD2900010u, Emit(move));
		Assert.Same(A64.Movt64, low.Instruction);
		Assert.Same(A64.Movt64Lsl32, higher.Instruction);
		Assert.Same(A64.Movt64Lsl48, high.Instruction);
		Assert.Same(A64.AddExtended64, address.Instruction);
		Assert.Same(frame, address.Operand1);
		Assert.Same(CPURegister.R16, address.Result.Register);
		Assert.Same(CPURegister.R16, address.Operand2.Register);
		Assert.Equal(0x8B3063B0u, Emit(address));
		Assert.Same(A64.Str64, store.Instruction);
		Assert.Same(CPURegister.R16, store.Operand1.Register);
		Assert.Equal(0UL, store.Operand2.ConstantUnsigned64);
		Assert.Same(CPURegister.ZERO, store.Operand3.Register);
		Assert.Equal(0xF900021Fu, Emit(store));
		Assert.True(store.Next.IsBlockEndInstruction);
	}

	[Fact]
	public void SafePointZeroing_RetainedSlotIsInitializedOnce()
	{
		var blocks = new BasicBlocks();
		var block = blocks.CreateBlock();
		var slot = new LocalStack(false).AllocateObject();
		slot.Offset = -32768;
		typeof(Operand).GetProperty(nameof(Operand.IsResolved)).SetValue(slot, true);
		var registers = new PhysicalRegisters(false);
		var frame = registers.Allocate64(CPURegister.FP);
		var value = registers.AllocateObject(CPURegister.R0);
		var context = new Context(block.AfterFirst);
		context.SetInstruction(A64.Str64, null, frame, Operand.Constant64_0, value);
		context.Node.RetainStackSlot(slot);
		context.Node.RetainStackSlot(slot);
		var method = (MethodCompiler)RuntimeHelpers.GetUninitializedObject(typeof(MethodCompiler));
		SetProperty(method, "StackFrame", frame);
		var stage = new SafePointStage();
		SetStageProperty(stage, "Architecture", new Architecture());
		SetStageProperty(stage, "BasicBlocks", blocks);
		SetStageProperty(stage, "MethodCompiler", method);
		var insertion = new Context(block.AfterFirst).InsertAfter();

		typeof(SafePointStage).GetMethod("ZeroReferenceSlots", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(stage, new object[] { insertion });

		var store = insertion.Node;
		Assert.Same(A64.Str64, store.Instruction);
		var address = store.Previous;
		Assert.Same(A64.AddExtended64, address.Instruction);
		Assert.Same(CPURegister.R16, address.Result.Register);
		Assert.Same(A64.Movt64Lsl48, address.Previous.Instruction);
		Assert.Same(A64.Movt64Lsl32, address.Previous.Previous.Instruction);
		Assert.Same(A64.Movt64, address.Previous.Previous.Previous.Instruction);
		Assert.Same(A64.Movw64, address.Previous.Previous.Previous.Previous.Instruction);
		Assert.Same(CPURegister.ZERO, store.Operand3.Register);
		Assert.Equal(0xF900021Fu, Emit(store));
	}

	private static Context CreateContext()
	{
		var block = new BasicBlocks().CreateBlock();
		return new Context(block.AfterFirst);
	}

	private static void SetProperty(object instance, string name, object value)
	{
		instance.GetType().GetField($"<{name}>k__BackingField", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(instance, value);
	}

	private static void SetStageProperty(BaseMethodCompilerStage stage, string name, object value)
	{
		typeof(BaseMethodCompilerStage).GetProperty(name, BindingFlags.Instance | BindingFlags.NonPublic).SetValue(stage, value);
	}

	private static uint Emit(Node node) => Arm64FloatingPointEncodingTests.EmitWord(node);
}
