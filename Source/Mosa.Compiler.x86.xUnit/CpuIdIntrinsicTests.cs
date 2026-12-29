// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Reflection;
using Mosa.Compiler.Framework;
using Xunit;

namespace Mosa.Compiler.x86.xUnit;

public class CpuIdIntrinsicTests
{
	[Theory]
	[InlineData("CpuIdEAX")]
	[InlineData("CpuIdEBX")]
	[InlineData("CpuIdECX")]
	[InlineData("CpuIdEDX")]
	public void LoweringPreservesRequestedSubleaf(string name)
	{
		var physical = new PhysicalRegisters(true);
		var virtuals = new VirtualRegisters(true);
		var result = virtuals.Allocate32();
		var leaf = virtuals.Allocate32();
		var subleaf = virtuals.Allocate32();
		var context = new Context(new BasicBlocks().CreateBlock().AfterFirst);
		var transform = new Transform();

		typeof(Transform).GetProperty(nameof(Transform.PhysicalRegisters)).SetValue(transform, physical);
		context.SetInstruction(IR.Add32, result, leaf, subleaf);
		var first = context.Node;
		var handler = typeof(X86).Assembly.GetType("Mosa.Compiler.x86.Intrinsic.IntrinsicMethods")
			.GetMethod(name, BindingFlags.NonPublic | BindingFlags.Static);

		handler.Invoke(null, [context, transform]);

		Assert.Same(X86.Mov32, first.Instruction);
		Assert.Same(CPURegister.EAX, first.Result.Register);
		Assert.Same(leaf, first.Operand1);
		Assert.Same(X86.Mov32, first.Next.Instruction);
		Assert.Same(CPURegister.ECX, first.Next.Result.Register);
		Assert.Same(subleaf, first.Next.Operand1);
		Assert.Same(X86.CpuId, first.Next.Next.Instruction);
	}
}
