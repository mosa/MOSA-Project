// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Reflection;
using Mosa.Compiler.Framework;
using Xunit;

namespace Mosa.Compiler.x86.xUnit;

public class RdSeedIntrinsicTests
{
	[Fact]
	public void LoweringDefinesOriginalBooleanReturn()
	{
		var registers = new VirtualRegisters(true);
		var result = registers.Allocate32();
		var output = registers.Allocate32();
		var context = new Context(new BasicBlocks().CreateBlock().AfterFirst);
		context.SetInstruction(IR.Move32, result, output);
		var transform = new Transform();
		typeof(Transform).GetProperty(nameof(Transform.VirtualRegisters)).SetValue(transform, registers);
		var handler = typeof(X86).Assembly.GetType("Mosa.Compiler.x86.Intrinsic.IntrinsicMethods")
			.GetMethod("RdSeed32", BindingFlags.NonPublic | BindingFlags.Static);

		handler.Invoke(null, [context, transform]);

		Assert.Same(X86.Movzx8To32, context.Instruction);
		Assert.Same(result, context.Result);
		var flag = context.Node.Previous;
		Assert.Same(X86.Setcc, flag.Instruction);
		Assert.Equal(ConditionCode.Carry, flag.ConditionCode);
		Assert.Same(flag.Result, context.Operand1);
		var store = flag.Previous;
		Assert.Same(X86.MovStore32, store.Instruction);
		Assert.Same(output, store.Operand1);
		Assert.Same(X86.RdSeed32, store.Previous.Instruction);
		Assert.Same(store.Previous.Result, store.Operand3);
	}
}
