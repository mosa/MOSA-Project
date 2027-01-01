// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.Framework;
using Mosa.Compiler.x64;
using Mosa.Compiler.x64.Transforms.BaseIR;
using Xunit;

namespace Mosa.Compiler.x64.xUnit;

public class X64DivUnsigned64TransformTests
{
	[Fact]
	public void DivisionUsesQuotientAsResult()
	{
		var registers = new VirtualRegisters(false);
		var dividend = registers.Allocate64();
		var divisor = registers.Allocate64();
		var result = registers.Allocate64();
		var node = new BasicBlocks().CreateBlock().AfterFirst;
		var context = new Context(node);
		context.SetInstruction(IR.DivUnsigned64, result, dividend, divisor);

		var transform = new Transform();
		typeof(Transform).GetProperty(nameof(Transform.VirtualRegisters)).SetValue(transform, registers);
		DivUnsigned64.Instance.Transform(context, transform);

		Assert.Same(X64.Mov64, node.Instruction);
		Assert.Same(Operand.Constant64_0, node.Operand1);
		var division = node.Next;
		Assert.Same(X64.Div64, division.Instruction);
		Assert.Same(result, division.Result2);
		Assert.NotSame(result, division.Result);
		Assert.Same(node.Result, division.Operand1);
		Assert.Same(dividend, division.Operand2);
		Assert.Same(divisor, division.Operand3);
	}
}
