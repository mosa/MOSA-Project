// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.Framework;
using Mosa.Compiler.x64.Transforms.Tweak;
using Xunit;

namespace Mosa.Compiler.x64.xUnit;

public class X64Store16TransformTests
{
	private static readonly PhysicalRegister[] Registers =
	[
		CPURegister.RAX, CPURegister.RBX, CPURegister.RSI, CPURegister.RDI, CPURegister.RDX
	];

	[Theory]
	[InlineData(0, 1, 2)]
	[InlineData(1, 0, 3)]
	public void ScratchRegisterDoesNotClobberAddressOperands(int addressCode, int offsetCode, int valueCode)
	{
		var registers = new PhysicalRegisters(false);
		var address = registers.Allocate64(Registers[addressCode]);
		var offset = registers.Allocate64(Registers[offsetCode]);
		var value = registers.Allocate64(Registers[valueCode]);
		var context = new Context(new BasicBlocks().CreateBlock().AfterFirst);
		context.SetInstruction(X64.MovStore16, null, address, offset, value);
		var transform = new Transform();
		typeof(Transform).GetProperty(nameof(Transform.PhysicalRegisters)).SetValue(transform, registers);

		Assert.True(MovStore16.Instance.Match(context, transform));
		MovStore16.Instance.Transform(context, transform);

		var firstExchange = context.Node.Previous.Previous;
		var store = context.Node.Previous;
		var secondExchange = context.Node;
		var temporary = store.Operand3;

		Assert.Same(X64.XChg64, firstExchange.Instruction);
		Assert.Same(X64.MovStore16, store.Instruction);
		Assert.Same(X64.XChg64, secondExchange.Instruction);
		Assert.Same(address, store.Operand1);
		Assert.Same(offset, store.Operand2);
		Assert.Equal(CPURegister.RDX, temporary.Register);
		Assert.NotEqual(address.Register, temporary.Register);
		Assert.NotEqual(offset.Register, temporary.Register);
		Assert.NotEqual(value.Register, temporary.Register);
		Assert.Same(temporary, store.Operand3);
		Assert.Same(temporary, firstExchange.Result);
		Assert.Same(value, firstExchange.Result2);
		Assert.Same(value, secondExchange.Result);
		Assert.Same(temporary, secondExchange.Result2);
	}
}
