// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Reflection;
using Mosa.Compiler.Framework;
using Xunit;

namespace Mosa.Compiler.x64.xUnit;

public class Memcpy256IntrinsicTests
{
	[Fact]
	public void LoweringCopiesBothSourceHalvesToDestination()
	{
		var registers = new VirtualRegisters(false);
		var destination = registers.Allocate64();
		var source = registers.Allocate64();
		var context = new Context(new BasicBlocks().CreateBlock().AfterFirst);
		context.SetInstruction(IR.Add64, registers.Allocate64(), destination, source);
		var load0 = context.Node;
		var transform = new Transform();
		typeof(Transform).GetProperty(nameof(Transform.VirtualRegisters)).SetValue(transform, registers);
		var handler = typeof(X64).Assembly.GetType("Mosa.Compiler.x64.Intrinsic.IntrinsicMethods")
			.GetMethod("Memcpy256", BindingFlags.NonPublic | BindingFlags.Static);

		handler.Invoke(null, [context, transform]);

		var load16 = load0.Next;
		var store0 = load16.Next;
		var store16 = store0.Next;

		Assert.Same(X64.MovupsLoad, load0.Instruction);
		Assert.Same(source, load0.Operand1);
		Assert.Same(Operand.Constant64_0, load0.Operand2);
		Assert.Same(X64.MovupsLoad, load16.Instruction);
		Assert.Same(source, load16.Operand1);
		Assert.Same(Operand.Constant64_16, load16.Operand2);
		Assert.NotSame(load0.Result, load16.Result);
		Assert.Same(X64.MovupsStore, store0.Instruction);
		Assert.Same(destination, store0.Operand1);
		Assert.Same(Operand.Constant64_0, store0.Operand2);
		Assert.Same(load0.Result, store0.Operand3);
		Assert.Same(X64.MovupsStore, store16.Instruction);
		Assert.Same(destination, store16.Operand1);
		Assert.Same(Operand.Constant64_16, store16.Operand2);
		Assert.Same(load16.Result, store16.Operand3);
		Assert.True(store16.Next.IsBlockEndInstruction);
	}
}
