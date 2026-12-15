// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.Framework;
using Mosa.Compiler.x64.Transforms.Tweak;
using Xunit;

namespace Mosa.Compiler.x64.xUnit;

public class X64Store64ConstantTests
{
	[Theory]
	[InlineData(0L, false)]
	[InlineData(1L, false)]
	[InlineData(-1L, false)]
	[InlineData((long)int.MinValue, false)]
	[InlineData((long)int.MaxValue, false)]
	[InlineData((long)int.MinValue - 1, true)]
	[InlineData((long)int.MaxValue + 1, true)]
	[InlineData((long)uint.MaxValue, true)]
	[InlineData(long.MinValue, true)]
	[InlineData(long.MaxValue, true)]
	[InlineData(3155378975999999999L, true)]
	[InlineData(621355968000000000L, true)]
	public void StoreMaterializesConstantsThatCannotBeSignExtendedFrom32Bits(long value, bool materialize)
	{
		var registers = new VirtualRegisters(false);
		var address = registers.Allocate64();
		var offset = Operand.CreateConstant32(8);
		var constant = Operand.CreateConstant64(value);
		var node = new BasicBlocks().CreateBlock().AfterFirst;
		var context = new Context(node);
		context.SetInstruction(X64.MovStore64, null, address, offset, constant);
		var transform = new Transform();
		typeof(Transform).GetProperty(nameof(Transform.VirtualRegisters)).SetValue(transform, registers);

		Assert.Contains(MovStore64.Instance, TweakTransforms.List);
		Assert.Equal(materialize, MovStore64.Instance.Match(context, transform));
		if (materialize)
		{
			MovStore64.Instance.Transform(context, transform);
			Assert.Same(X64.Mov64, node.Previous.Instruction);
			Assert.Same(constant, node.Previous.Operand1);
			Assert.True(node.Previous.Result.IsVirtualRegister);
			Assert.True(node.Previous.Result.IsInt64);
			Assert.Same(node.Previous.Result, node.Operand3);
			Assert.False(MovStore64.Instance.Match(context, transform));
		}
		else
		{
			Assert.Same(constant, node.Operand3);
		}
		Assert.Same(X64.MovStore64, node.Instruction);
		Assert.Same(address, node.Operand1);
		Assert.Same(offset, node.Operand2);
	}
}
