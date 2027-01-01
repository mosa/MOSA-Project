// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Reflection;
using Mosa.Compiler.Framework;
using Xunit;

namespace Mosa.Compiler.x64.xUnit;

public class PortInputIntrinsicTests
{
	[Fact]
	public void In32PreservesFullResult()
	{
		var registers = new VirtualRegisters(false);
		var result = registers.Allocate32();
		var port = registers.Allocate32();
		var context = new Context(new BasicBlocks().CreateBlock().AfterFirst);
		context.SetInstruction(IR.Move32, result, port);
		var handler = typeof(X64).Assembly.GetType("Mosa.Compiler.x64.Intrinsic.IntrinsicMethods")
			.GetMethod("In32", BindingFlags.NonPublic | BindingFlags.Static);

		handler.Invoke(null, [context, new Transform()]);

		Assert.Same(X64.In32, context.Instruction);
		Assert.Same(result, context.Result);
		Assert.Same(port, context.Operand1);
		Assert.True(context.Node.Next.IsBlockEndInstruction);
	}
}
