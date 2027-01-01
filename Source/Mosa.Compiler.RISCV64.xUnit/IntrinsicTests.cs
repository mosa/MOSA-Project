// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Reflection;
using System.Runtime.CompilerServices;
using Mosa.Compiler.Common.Exceptions;
using Mosa.Compiler.Framework;
using Mosa.Compiler.RISCV64.Transforms.Stack;
using Mosa.Runtime;
using Xunit;
using RV = Mosa.Compiler.RISCV64.RISCV64;
using Register = Mosa.Compiler.RISCV64.CPURegister;

namespace Mosa.Compiler.RISCV64.xUnit;

public sealed class IntrinsicTests
{
	[Fact]
	public void NopAndEbreak_AreDiscoveredAndEmitted()
	{
		var architecture = new Architecture();
		var nop = architecture.GetInstrinsicMethod("Mosa.Compiler.RISCV64.Intrinsic::Nop");
		var ebreak = architecture.GetInstrinsicMethod("Mosa.Compiler.RISCV64.Intrinsic::Ebreak");
		Assert.NotNull(nop);
		Assert.NotNull(ebreak);
		var block = new BasicBlocks().CreateBlock();
		var context = new Context(block.AfterFirst);
		nop(context, null);
		Assert.Same(RV.Nop, context.Instruction);
		ebreak(context, null);
		Assert.Same(RV.Ebreak, context.Instruction);
	}

	[Fact]
	public void CsrReads_UseNonDestructiveZeroSourceAndValidatedAddress()
	{
		AssertCsrRead("ReadCsrrw", RV.Csrrs);
		AssertCsrRead("ReadCsrrs", RV.Csrrs);
		AssertCsrRead("ReadCsrrc", RV.Csrrs);
	}

	private static void AssertCsrRead(string name, BaseInstruction expected)
	{
		var architecture = new Architecture();
		var method = architecture.GetInstrinsicMethod($"Mosa.Compiler.RISCV64.Intrinsic::{name}");
		Assert.NotNull(method);
		var block = new BasicBlocks().CreateBlock();
		var context = new Context(block.AfterFirst);
		var registers = new VirtualRegisters(false);
		var result = registers.Allocate64();
		context.SetInstruction(IR.Move64, result, Operand.CreateConstant64(0x305));
		context.Operand1 = Operand.CreateConstant64(0x305);
		method(context, null);
		Assert.Same(expected, context.Instruction);
		Assert.Same(result, context.Result);
		Assert.Equal(Register.Zero, context.Operand1.Register);
		Assert.Equal(0x305UL, context.Operand2.ConstantUnsigned64);
	}

	[Fact]
	public void CsrRead_ResolvesSingleConstantMoveDefinition()
	{
		var architecture = new Architecture();
		var method = architecture.GetInstrinsicMethod("Mosa.Compiler.RISCV64.Intrinsic::ReadCsrrw");
		var block = new BasicBlocks().CreateBlock();
		var registers = new VirtualRegisters(false);
		var address = registers.Allocate64();
		var extended = registers.Allocate64();
		var context = new Context(block.AfterFirst);
		context.SetInstruction(IR.Move32, address, Operand.CreateConstant32(0x300));
		context.AppendInstruction(IR.SignExtend32x64, extended, address);
		context.AppendInstruction(IR.IntrinsicMethodCall, registers.Allocate64(), extended);
		Assert.Same(extended, context.Operand1);
		Assert.True(extended.IsDefinedOnce);
		Assert.Same(IR.SignExtend32x64, extended.Definitions[0].Instruction);
		method(context, null);
		Assert.Equal(0x300UL, context.Operand2.ConstantUnsigned64);
	}

	[Fact]
	public void CsrRead_RejectsNonconstantVirtualAddress()
	{
		var architecture = new Architecture();
		var method = architecture.GetInstrinsicMethod("Mosa.Compiler.RISCV64.Intrinsic::ReadCsrrw");
		var block = new BasicBlocks().CreateBlock();
		var registers = new VirtualRegisters(false);
		var address = registers.Allocate64();
		var context = new Context(block.AfterFirst);
		context.SetInstruction(IR.IntrinsicMethodCall, registers.Allocate64(), address);
		Assert.Throws<CompilerException>(() => method(context, null));
	}

	[Fact]
	public void FrameJump_SnapshotsInputsBeforeReplacingFrame()
	{
		var architecture = new Architecture();
		var method = architecture.GetInstrinsicMethod("Mosa.Compiler.RISCV64.Intrinsic::FrameJump");
		var physical = new PhysicalRegisters(false);
		var transform = CreateTransform(physical);
		var block = new BasicBlocks().CreateBlock();
		var context = new Context(block.AfterFirst);
		var address = physical.Allocate64(Register.A0);
		var stack = physical.Allocate64(Register.A1);
		var frame = physical.Allocate64(Register.A2);
		var exception = physical.Allocate64(Register.A3);
		context.SetInstruction(IR.IntrinsicMethodCall, null, address, stack, frame, exception);
		method(context, transform);
		var nodes = Nodes(block);
		Assert.Equal(7, nodes.Count);
		Assert.Equal(Register.T0, nodes[0].Result.Register);
		Assert.Same(address, nodes[0].Operand1);
		Assert.Equal(Register.T4, nodes[1].Result.Register);
		Assert.Same(stack, nodes[1].Operand1);
		Assert.Equal(Register.T3, nodes[2].Result.Register);
		Assert.Same(frame, nodes[2].Operand1);
		Assert.Equal(Register.T1, nodes[3].Result.Register);
		Assert.Same(exception, nodes[3].Operand1);
		Assert.Equal(Register.SP, nodes[4].Result.Register);
		Assert.Equal(Register.S0, nodes[5].Result.Register);
		Assert.Same(RV.Jalr, nodes[6].Instruction);
		Assert.Equal(Register.Zero, nodes[6].Result.Register);
		Assert.DoesNotContain(nodes, node => node.Result?.IsPhysicalRegister == true && node.Result.Register == Register.T2);
	}

	[Fact]
	public void LocalHandlerJump_PreservesStackAdjustmentAndTerminatesBlock()
	{
		var architecture = new Architecture();
		var method = architecture.GetInstrinsicMethod("Mosa.Compiler.RISCV64.Intrinsic::LocalHandlerJump");
		var physical = new PhysicalRegisters(false);
		var transform = CreateTransform(physical);
		var blocks = new BasicBlocks();
		var block = blocks.CreateBlock();
		var next = blocks.CreateBlock();
		block.NextBlocks.Add(next);
		next.PreviousBlocks.Add(block);
		var context = new Context(block.AfterFirst);
		context.SetInstruction(IR.IntrinsicMethodCall, null,
			physical.Allocate64(Register.A0), physical.Allocate64(Register.A1), physical.Allocate64(Register.A2));
		method(context, transform);
		Assert.Empty(block.NextBlocks);
		Assert.Empty(next.PreviousBlocks);
		var nodes = Nodes(block);
		Assert.Equal(8, nodes.Count);
		Assert.Same(RV.Jalr, nodes[7].Instruction);
		Assert.Equal(-16L, nodes[4].Operand2.ConstantSigned64);
		Assert.DoesNotContain(nodes, node => node.Result?.IsPhysicalRegister == true && node.Result.Register == Register.T2);
	}

	[Fact]
	public void CallExceptionFunclet_SavesDispatcherAndProtectedSlots()
	{
		var architecture = new Architecture();
		var method = architecture.GetInstrinsicMethod("Mosa.Compiler.RISCV64.Intrinsic::CallExceptionFunclet");
		var physical = new PhysicalRegisters(false);
		var transform = CreateTransform(physical);
		var block = new BasicBlocks().CreateBlock();
		var context = new Context(block.AfterFirst);
		var result = physical.Allocate32(Register.A6);
		context.SetInstruction(IR.IntrinsicMethodCall, result, new List<Operand>
		{
			physical.Allocate64(Register.A0), physical.Allocate64(Register.A1), physical.Allocate64(Register.A2),
			physical.Allocate32(Register.A3), physical.Allocate32(Register.A4), physical.Allocate64(Register.A5),
		});
		method(context, transform);
		var nodes = Nodes(block);
		Assert.Contains(nodes, node => node.Instruction == RV.Ld && node.Result.Register == Register.T3 && node.Operand1.Register == Register.T3 && node.Operand2.ConstantUnsigned64 == 0);
		Assert.Contains(nodes, node => node.Instruction == RV.Sd && node.Operand2.ConstantUnsigned64 == (ulong)ExceptionDispatchLayout.FramePointerOffset(8));
		Assert.Contains(nodes, node => node.Instruction == RV.Sd && node.Operand2.ConstantUnsigned64 == (ulong)ExceptionDispatchLayout.LinkRegisterOffset(8));
		Assert.Contains(nodes, node => node.Instruction == RV.Sd && node.Operand2.ConstantUnsigned64 == (ulong)ExceptionDispatchLayout.SavedExceptionOffset(8));
		Assert.Contains(nodes, node => node.Instruction == RV.Sd && node.Operand2.ConstantUnsigned64 == (ulong)ExceptionDispatchLayout.SavedLeaveTargetOffset(8));
		Assert.Contains(nodes, node => node.Instruction == RV.Sw && node.Operand2.ConstantUnsigned64 == (ulong)ExceptionDispatchLayout.ContextSlotOffset(8));
		Assert.Contains(nodes, node => node.Instruction == RV.Sw && node.Operand2.ConstantUnsigned64 == (ulong)ExceptionDispatchLayout.ObjectSlotOffset(8));
		Assert.Contains(nodes, node => node.Instruction == RV.Sd && node.Operand2.ConstantUnsigned64 == (ulong)ExceptionDispatchLayout.PreviousContextOffset(8));
		Assert.Contains(nodes, node => node.Instruction == RV.Sd && node.Operand2.ConstantUnsigned64 == (ulong)ExceptionDispatchLayout.PreviousObjectOffset(8));
		var callIndex = nodes.FindIndex(node => node.Instruction == RV.CallRegister);
		Assert.True(callIndex > 0);
		Assert.Equal(Register.A0, nodes[callIndex].Operand1.Register);
		Assert.Equal(Register.S0, nodes[callIndex - 1].Result.Register);
		Assert.Same(RV.Addiw, nodes[callIndex + 1].Instruction);
		Assert.Same(result, nodes[callIndex + 1].Result);
	}

	[Fact]
	public void ResumeExceptionFunclet_RestoresSharedDispatcherLayout()
	{
		var architecture = new Architecture();
		var method = architecture.GetInstrinsicMethod("Mosa.Compiler.RISCV64.Intrinsic::ResumeExceptionFunclet");
		var physical = new PhysicalRegisters(false);
		var transform = CreateTransform(physical);
		typeof(MethodCompiler).GetField("<ExceptionRegister>k__BackingField", BindingFlags.Instance | BindingFlags.NonPublic)
			.SetValue(transform.MethodCompiler, physical.Allocate64(Register.T1));
		typeof(MethodCompiler).GetField("<LeaveTargetRegister>k__BackingField", BindingFlags.Instance | BindingFlags.NonPublic)
			.SetValue(transform.MethodCompiler, physical.Allocate64(Register.T2));
		typeof(MethodCompiler).GetField("<LinkRegister>k__BackingField", BindingFlags.Instance | BindingFlags.NonPublic)
			.SetValue(transform.MethodCompiler, physical.Allocate64(Register.RA));
		var block = new BasicBlocks().CreateBlock();
		var context = new Context(block.AfterFirst);
		context.SetInstruction(IR.IntrinsicMethodCall, null, physical.Allocate64(Register.A0), physical.Allocate32(Register.A1));
		method(context, transform);
		var nodes = Nodes(block);
		Assert.Contains(nodes, node => node.Instruction == RV.Sw && node.Operand2.ConstantUnsigned64 == (ulong)ExceptionDispatchLayout.CompletionStatusOffset(8));
		Assert.Contains(nodes, node => node.Instruction == RV.Ld && node.Result.Register == Register.T1 && node.Operand2.ConstantUnsigned64 == (ulong)ExceptionDispatchLayout.SavedExceptionOffset(8));
		Assert.Contains(nodes, node => node.Instruction == RV.Ld && node.Result.Register == Register.T2 && node.Operand2.ConstantUnsigned64 == (ulong)ExceptionDispatchLayout.SavedLeaveTargetOffset(8));
		Assert.Contains(nodes, node => node.Instruction == RV.Lw && node.Operand2.ConstantUnsigned64 == (ulong)ExceptionDispatchLayout.ContextSlotOffset(8));
		Assert.Contains(nodes, node => node.Instruction == RV.Lw && node.Operand2.ConstantUnsigned64 == (ulong)ExceptionDispatchLayout.ObjectSlotOffset(8));
		Assert.Contains(nodes, node => node.Instruction == RV.Ld && node.Result.Register == Register.RA && node.Operand2.ConstantUnsigned64 == (ulong)ExceptionDispatchLayout.SavedLinkOffset(8));
		Assert.Equal(Register.SP, nodes[^2].Result.Register);
		Assert.Same(RV.Ret, nodes[^1].Instruction);
	}

	[Fact]
	public void ExceptionFuncletReturn_RestoresAndReturnsBooleanStatus()
	{
		var physical = new PhysicalRegisters(false);
		var transform = CreateTransform(physical);
		typeof(MethodCompiler).GetField("<ExceptionRegister>k__BackingField", BindingFlags.Instance | BindingFlags.NonPublic)
			.SetValue(transform.MethodCompiler, physical.Allocate64(Register.T1));
		typeof(MethodCompiler).GetField("<LeaveTargetRegister>k__BackingField", BindingFlags.Instance | BindingFlags.NonPublic)
			.SetValue(transform.MethodCompiler, physical.Allocate64(Register.T2));
		typeof(MethodCompiler).GetField("<LinkRegister>k__BackingField", BindingFlags.Instance | BindingFlags.NonPublic)
			.SetValue(transform.MethodCompiler, physical.Allocate64(Register.RA));
		var blocks = new BasicBlocks();
		var block = blocks.CreateBlock();
		var next = blocks.CreateBlock();
		block.NextBlocks.Add(next);
		next.PreviousBlocks.Add(block);
		var context = new Context(block.AfterFirst);
		context.SetInstruction(IR.ExceptionFuncletReturn, null, Operand.Constant32_0, physical.Allocate64(Register.A3));
		ExceptionFuncletReturnTransform.Instance.Transform(context, transform);
		var nodes = Nodes(block);
		Assert.Empty(block.NextBlocks);
		Assert.Empty(next.PreviousBlocks);
		Assert.Same(RV.Sltu, nodes[^2].Instruction);
		Assert.Equal(Register.A0, nodes[^2].Result.Register);
		Assert.Same(RV.Ret, nodes[^1].Instruction);
	}

	[Fact]
	public void AtomicCompareExchange_PreservesInputsAndCanonicalizes32BitComparand()
	{
		var architecture = new Architecture();
		var method = architecture.GetInstrinsicMethod("Mosa.Compiler.RISCV64.Intrinsic::AtomicCompareExchange32");
		Assert.NotNull(method);
		var physical = new PhysicalRegisters(false);
		var virtualRegisters = new VirtualRegisters(false);
		var transform = CreateTransform(physical);
		typeof(Transform).GetProperty(nameof(Transform.VirtualRegisters)).SetValue(transform, virtualRegisters);
		var blocks = new BasicBlocks();
		typeof(Transform).GetProperty(nameof(Transform.BasicBlocks)).SetValue(transform, blocks);
		var block = blocks.CreateBlock();
		var context = new Context(block.AfterFirst);
		var address = physical.Allocate64(Register.T0);
		var value = physical.Allocate32(Register.A0);
		var comparand = physical.Allocate32(Register.A1);
		var result = virtualRegisters.Allocate32();
		context.SetInstruction(IR.IntrinsicMethodCall, result, new List<Operand> { address, value, comparand });

		method(context, transform);

		var allNodes = blocks.SelectMany(Nodes).ToList();
		var addressCopy = allNodes.Single(node => node.Instruction == RV.Addi && node.Operand1 == address).Result;
		var stores = allNodes.Where(node => node.Instruction == RV.ScW).ToList();
		Assert.Equal(2, stores.Count);
		Assert.All(stores, store =>
		{
			Assert.Equal(addressCopy, store.Operand1);
			Assert.Equal(Register.T0, store.Result.Register);
		});
		Assert.Contains(allNodes, node => node.Instruction == RV.Addiw && node.Result.IsVirtualRegister && node.Operand1 == comparand);
	}

	private static Transform CreateTransform(PhysicalRegisters physical)
	{
		var methodCompiler = (MethodCompiler)RuntimeHelpers.GetUninitializedObject(typeof(MethodCompiler));
		typeof(MethodCompiler).GetField("<StackFrame>k__BackingField", BindingFlags.Instance | BindingFlags.NonPublic)
			.SetValue(methodCompiler, physical.Allocate64(Register.S0));
		typeof(MethodCompiler).GetField("<StackPointer>k__BackingField", BindingFlags.Instance | BindingFlags.NonPublic)
			.SetValue(methodCompiler, physical.Allocate64(Register.SP));
		typeof(MethodCompiler).GetField("<ExceptionRegister>k__BackingField", BindingFlags.Instance | BindingFlags.NonPublic)
			.SetValue(methodCompiler, physical.Allocate64(Register.T1));
		typeof(MethodCompiler).GetField("<LeaveTargetRegister>k__BackingField", BindingFlags.Instance | BindingFlags.NonPublic)
			.SetValue(methodCompiler, physical.Allocate64(Register.T2));
		typeof(MethodCompiler).GetField("<LinkRegister>k__BackingField", BindingFlags.Instance | BindingFlags.NonPublic)
			.SetValue(methodCompiler, physical.Allocate64(Register.RA));
		var transform = new Transform();
		typeof(Transform).GetProperty(nameof(Transform.MethodCompiler)).SetValue(transform, methodCompiler);
		typeof(Transform).GetProperty(nameof(Transform.PhysicalRegisters)).SetValue(transform, physical);
		return transform;
	}

	private static List<Node> Nodes(BasicBlock block)
	{
		var nodes = new List<Node>();
		for (var node = block.First.Next; !node.IsBlockEndInstruction; node = node.Next)
			if (!node.IsEmptyOrNop)
				nodes.Add(node);
		return nodes;
	}

	[Fact]
	public void CsrRead_RejectsInvalidAddress()
	{
		var architecture = new Architecture();
		var method = architecture.GetInstrinsicMethod("Mosa.Compiler.RISCV64.Intrinsic::ReadCsrrw");
		var block = new BasicBlocks().CreateBlock();
		var context = new Context(block.AfterFirst);
		context.Operand1 = Operand.CreateConstant64(0x1000);
		Assert.Throws<CompilerException>(() => method(context, null));
	}
}
