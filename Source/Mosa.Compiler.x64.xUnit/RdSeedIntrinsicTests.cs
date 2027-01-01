// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Reflection;
using Mosa.Compiler.Framework;
using Xunit;

namespace Mosa.Compiler.x64.xUnit;

public class RdSeedIntrinsicTests
{
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void LoweringDefinesOriginalBooleanReturn(bool is64Bit)
	{
		var registers = new VirtualRegisters(false);
		var result = registers.Allocate32();
		var output = registers.Allocate64();
		var context = new Context(new BasicBlocks().CreateBlock().AfterFirst);
		context.SetInstruction(IR.Move32, result, output);
		var transform = new Transform();
		typeof(Transform).GetProperty(nameof(Transform.VirtualRegisters)).SetValue(transform, registers);
		var handler = typeof(X64).Assembly.GetType("Mosa.Compiler.x64.Intrinsic.IntrinsicMethods")
			.GetMethod(is64Bit ? "RdSeed64" : "RdSeed32", BindingFlags.NonPublic | BindingFlags.Static);

		handler.Invoke(null, [context, transform]);

		Assert.Same(X64.Movzx8To32, context.Instruction);
		Assert.Same(result, context.Result);
		var flag = context.Node.Previous;
		Assert.Same(X64.Setcc, flag.Instruction);
		Assert.Equal(ConditionCode.Carry, flag.ConditionCode);
		Assert.Same(flag.Result, context.Operand1);
		var store = flag.Previous;
		Assert.Same(is64Bit ? X64.MovStore64 : X64.MovStore32, store.Instruction);
		Assert.Same(output, store.Operand1);
		Assert.Same(is64Bit ? X64.RdSeed64 : X64.RdSeed32, store.Previous.Instruction);
		Assert.Same(store.Previous.Result, store.Operand3);
		Assert.Equal(is64Bit, store.Operand3.IsInt64);
	}
}
