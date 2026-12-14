// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.Framework;
using Mosa.Compiler.x64.Transforms.BaseIR;
using Xunit;

namespace Mosa.Compiler.x64.xUnit;

public class X64RemSigned64TransformTests
{
	[Fact]
	public void UsesSignExtendedDividendAndSignedRemainder()
	{
		var registers = new VirtualRegisters(false);
		var dividend = registers.Allocate64();
		var divisor = registers.Allocate64();
		var result = registers.Allocate64();
		var node = new BasicBlocks().CreateBlock().AfterFirst;
		var context = new Context(node);
		context.SetInstruction(IR.RemSigned64, result, dividend, divisor);
		var transform = new Transform();
		typeof(Transform).GetProperty(nameof(Transform.VirtualRegisters)).SetValue(transform, registers);

		RemSigned64.Instance.Transform(context, transform);

		Assert.Same(X64.Cdq64, node.Instruction);
		Assert.Same(dividend, node.Operand1);
		Assert.True(node.Result.IsInt64);
		var division = node.Next;
		Assert.Same(X64.IDiv64, division.Instruction);
		Assert.True(division.Result.IsInt64);
		Assert.Same(result, division.Result2);
		Assert.Same(dividend, division.Operand1);
		Assert.Same(node.Result, division.Operand2);
		Assert.Same(divisor, division.Operand3);
	}
}
