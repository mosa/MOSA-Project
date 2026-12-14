// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.Framework;
using Mosa.Compiler.x64;
using Mosa.Compiler.x64.Transforms.FixedRegisters;
using Xunit;

namespace Mosa.Compiler.x64.xUnit;

public class X64Mul32TransformTests
{
	[Fact]
	public void MultiplyUses32BitInstructionsAndFixedRegisters()
	{
		var registers = new PhysicalRegisters(false);
		var left = registers.Allocate32(CPURegister.R8);
		var right = registers.Allocate32(CPURegister.R9);
		var low = registers.Allocate32(CPURegister.R10);
		var high = registers.Allocate32(CPURegister.R11);
		var node = new BasicBlocks().CreateBlock().AfterFirst;
		var context = new Context(node);
		context.SetInstruction2(X64.Mul32, low, high, left, right);

		var transform = new Transform();
		typeof(Transform).GetProperty(nameof(Transform.PhysicalRegisters)).SetValue(transform, registers);
		Mul32.Instance.Transform(context, transform);

		Assert.Same(X64.Mov32, node.Instruction);
		Assert.Same(CPURegister.RAX, node.Result.Register);
		Assert.Same(left, node.Operand1);
		var multiply = node.Next;
		Assert.Same(X64.Mul32, multiply.Instruction);
		Assert.Same(CPURegister.RAX, multiply.Result.Register);
		Assert.Same(CPURegister.RDX, multiply.Result2.Register);
		Assert.Same(right, multiply.Operand2);
		Assert.Same(X64.Mov32, multiply.Next.Instruction);
		Assert.Same(low, multiply.Next.Result);
		Assert.Same(X64.Mov32, multiply.Next.Next.Instruction);
		Assert.Same(high, multiply.Next.Next.Result);
	}
}
