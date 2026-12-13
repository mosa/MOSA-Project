// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Reflection;
using Mosa.Compiler.Framework;
using Mosa.Compiler.x64;
using Xunit;

namespace Mosa.Compiler.x64.xUnit;

public class X64FrameCallTests
{
	[Fact]
	public void FrameCallRetU8UsesTheFullRaxReturnValue()
	{
		var physicalRegisters = new PhysicalRegisters(false);
		var result = physicalRegisters.Allocate64(CPURegister.R9);
		var address = physicalRegisters.Allocate64(CPURegister.R10);
		var node = new BasicBlocks().CreateBlock().AfterFirst;
		new Context(node).SetInstruction(IR.Move64, result, address);

		var transform = new Transform();
		typeof(Transform).GetProperty(nameof(Transform.PhysicalRegisters)).SetValue(transform, physicalRegisters);
		var intrinsic = typeof(Architecture).Assembly.GetType("Mosa.Compiler.x64.Intrinsic.IntrinsicMethods")
			.GetMethod("FrameCallRetU8", BindingFlags.NonPublic | BindingFlags.Static);
		intrinsic.Invoke(null, [new Context(node), transform]);

		Assert.Same(X64.Call, node.Instruction);
		Assert.Same(address, node.Operand1);
		var generate = node.Next;
		Assert.Same(IR.Gen, generate.Instruction);
		Assert.Same(CPURegister.RAX, generate.Result.Register);
		var move = generate.Next;
		Assert.Same(X64.Mov64, move.Instruction);
		Assert.Same(result, move.Result);
		Assert.Same(CPURegister.RAX, move.Operand1.Register);
		Assert.True(move.Operand1.IsInt64);
		Assert.True(move.Next.IsBlockEndInstruction);
	}

	[Fact]
	public void FrameCallRetR8CopiesAllBitsFromXmm0()
	{
		var physicalRegisters = new PhysicalRegisters(false);
		var result = physicalRegisters.Allocate64(CPURegister.R9);
		var address = physicalRegisters.Allocate64(CPURegister.R10);
		var node = new BasicBlocks().CreateBlock().AfterFirst;
		new Context(node).SetInstruction(IR.Move64, result, address);

		var transform = new Transform();
		typeof(Transform).GetProperty(nameof(Transform.PhysicalRegisters)).SetValue(transform, physicalRegisters);
		var intrinsic = typeof(Architecture).Assembly.GetType("Mosa.Compiler.x64.Intrinsic.IntrinsicMethods")
			.GetMethod("FrameCallRetR8", BindingFlags.NonPublic | BindingFlags.Static);
		intrinsic.Invoke(null, [new Context(node), transform]);

		Assert.Same(X64.Call, node.Instruction);
		Assert.Same(address, node.Operand1);
		var generate = node.Next;
		Assert.Same(IR.Gen, generate.Instruction);
		Assert.Same(CPURegister.XMM0, generate.Result.Register);
		var move = generate.Next;
		Assert.Same(X64.Movdi64sd, move.Instruction);
		Assert.Same(result, move.Result);
		Assert.Same(generate.Result, move.Operand1);
		Assert.True(move.Next.IsBlockEndInstruction);
	}
}
