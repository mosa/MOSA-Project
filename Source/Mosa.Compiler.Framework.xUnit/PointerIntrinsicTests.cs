// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Reflection;
using Xunit;

namespace Mosa.Compiler.Framework.xUnit;

public class PointerIntrinsicTests
{
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public void LoadPointerUsesNativeWidth(bool is32Bit)
	{
		var registers = new VirtualRegisters(is32Bit);
		var result = is32Bit ? registers.Allocate32() : registers.Allocate64();
		var address = is32Bit ? registers.Allocate32() : registers.Allocate64();
		var offset = registers.Allocate32();
		var node = new BasicBlocks().CreateBlock().AfterFirst;
		new Context(node).SetInstruction(is32Bit ? IR.Load32 : IR.Load64, result, address, offset);

		var transform = new Transform();
		typeof(Transform).GetProperty(nameof(Transform.Is32BitPlatform)).SetValue(transform, is32Bit);
		var intrinsic = typeof(Transform).Assembly.GetType("Mosa.Compiler.Framework.Intrinsics.IntrinsicMethods")
			.GetMethod("LoadPointer", BindingFlags.NonPublic | BindingFlags.Static);
		intrinsic.Invoke(null, [new Context(node), transform]);

		Assert.Same(is32Bit ? IR.Load32 : IR.Load64, node.Instruction);
		Assert.Same(result, node.Result);
		Assert.Same(address, node.Operand1);
		Assert.Same(offset, node.Operand2);
	}
}
