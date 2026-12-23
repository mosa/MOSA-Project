// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Reflection;
using System.Runtime.CompilerServices;
using Mosa.Compiler.Framework.Stages;
using Xunit;

namespace Mosa.Compiler.Framework.xUnit;

public sealed class StackSlotRetentionTests
{
	[Fact]
	public void InstructionReuseClearsRetainedSlots()
	{
		var node = new Node(IR.Move64);
		var slot = CreateObjectSlot(-8, true);
		node.RetainStackSlot(slot);
		node.RetainStackSlot(slot);

		Assert.Same(slot, Assert.Single(node.StackSlots));

		node.SetInstruction(IR.Move32);

		Assert.Empty(node.StackSlots);
	}

	[Fact]
	public void GenericOperandReplacementDoesNotRetainSlots()
	{
		var node = new Node(IR.Move64);
		var slot = CreateObjectSlot(-8, true);
		var replacement = Operand.Constant64_0;
		node.SetInstruction(IR.Move64, Operand.Constant64_0, slot);
		node.ReplaceOperand(slot, replacement);

		Assert.Same(replacement, node.Operand1);
		Assert.Empty(node.StackSlots);
	}

	[Fact]
	public void RetainedUnresolvedSlotIsCollectedAfterResolution()
	{
		var blocks = new BasicBlocks();
		blocks.CreatePrologueBlock();
		var block = blocks.CreateBlock();
		var slot = CreateObjectSlot(-8, false);
		var address = block.AfterFirst;
		address.SetInstruction(IR.Move64, Operand.Constant64_0, Operand.Constant64_0);
		address.Offset = 4;
		address.RetainStackSlot(slot);
		var next = new Node(IR.Move64, Operand.Constant64_0, Operand.Constant64_0) { Offset = 8 };
		address.Insert(next);
		var last = new Node(IR.Move64, Operand.Constant64_0, Operand.Constant64_0) { Offset = 12 };
		next.Insert(last);
		block.Last.Offset = 16;
		SetResolved(slot);

		var stage = CreateLayoutStage(blocks, out var methodData);
		Invoke(stage, "CollectGCStackEntries");

		var entry = Assert.Single(methodData.GCStackEntries);
		Assert.Equal(-8, entry.StackOffset);
		Assert.True(entry.IsObject);
		Assert.Equal(8, entry.Start);
		Assert.Equal(5, entry.Length);
	}

	[Fact]
	public void DirectThenRetainedAccess_ExtendsSlotThroughMethodEnd()
	{
		var blocks = new BasicBlocks();
		blocks.CreatePrologueBlock();
		var block = blocks.CreateBlock();
		var slot = CreateObjectSlot(-8, true);
		var architecture = new Mosa.Compiler.x64.Architecture();
		var registers = new PhysicalRegisters(false);
		var frame = registers.Allocate64(architecture.StackFrameRegister);
		var value = registers.AllocateObject(architecture.ReturnRegister);
		var direct = block.AfterFirst;
		direct.SetInstruction(Mosa.Compiler.x64.X64.Mov64, null, frame, slot, value);
		direct.Instruction = new MemoryWriteInstruction();
		direct.Offset = 0;
		var retained = new Node(IR.Move64, Operand.Constant64_0, Operand.Constant64_0) { Offset = 4 };
		retained.RetainStackSlot(slot);
		direct.Insert(retained);
		var last = new Node(IR.Move64, Operand.Constant64_0, Operand.Constant64_0) { Offset = 8 };
		retained.Insert(last);
		block.Last.Offset = 12;
		var stage = CreateLayoutStage(blocks, out var methodData);
		SetStageProperty(stage, "Architecture", architecture);

		Invoke(stage, "CollectGCStackEntries");

		var entry = Assert.Single(methodData.GCStackEntries);
		Assert.Equal(4, entry.Start);
		Assert.Equal(5, entry.Length);
	}

	private static Operand CreateObjectSlot(long offset, bool resolved)
	{
		var slot = new LocalStack(false).AllocateObject();
		slot.Offset = offset;
		if (resolved)
			SetResolved(slot);
		return slot;
	}

	private static void SetResolved(Operand operand)
	{
		typeof(Operand).GetProperty(nameof(Operand.IsResolved)).SetValue(operand, true);
	}

	private static SafePointLayoutStage CreateLayoutStage(BasicBlocks blocks, out MethodData methodData)
	{
		var method = (MethodCompiler)RuntimeHelpers.GetUninitializedObject(typeof(MethodCompiler));
		methodData = (MethodData)RuntimeHelpers.GetUninitializedObject(typeof(MethodData));
		typeof(MethodData).GetField("<GCStackEntries>k__BackingField", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(methodData, new List<GCStackEntry>());
		typeof(MethodCompiler).GetField("<MethodData>k__BackingField", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(method, methodData);
		var stage = new SafePointLayoutStage();
		SetStageProperty(stage, "BasicBlocks", blocks);
		SetStageProperty(stage, "MethodCompiler", method);
		return stage;
	}

	private static void SetStageProperty(BaseMethodCompilerStage stage, string name, object value)
	{
		typeof(BaseMethodCompilerStage).GetProperty(name, BindingFlags.Instance | BindingFlags.NonPublic).SetValue(stage, value);
	}

	private static void Invoke(SafePointLayoutStage stage, string name)
	{
		typeof(SafePointLayoutStage).GetMethod(name, BindingFlags.Instance | BindingFlags.NonPublic).Invoke(stage, null);
	}

	private sealed class MemoryWriteInstruction : BaseInstruction
	{
		public MemoryWriteInstruction() : base(0, 3)
		{
		}

		public override bool IsMemoryWrite => true;
	}
}
