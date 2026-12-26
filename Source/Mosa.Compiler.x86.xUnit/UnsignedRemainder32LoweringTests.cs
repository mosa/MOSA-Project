// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Runtime.CompilerServices;
using Mosa.Compiler.Framework;
using Mosa.Compiler.Framework.Linker;
using Xunit;

namespace Mosa.Compiler.x86.xUnit;

public sealed class UnsignedRemainder32LoweringTests
{
	[Fact]
	public void VariableUnsignedRemainderUsesOneHardwareDivideAndEdxResult()
	{
		var virtualRegisters = new VirtualRegisters(true);
		var physicalRegisters = new PhysicalRegisters(true);
		var dividend = virtualRegisters.Allocate32();
		var divisor = virtualRegisters.Allocate32();
		var result = virtualRegisters.Allocate32();
		var context = new Context(new BasicBlocks().CreateBlock().AfterFirst);
		var transform = new Transform();

		typeof(Transform).GetProperty(nameof(Transform.VirtualRegisters)).SetValue(transform, virtualRegisters);
		typeof(Transform).GetProperty(nameof(Transform.PhysicalRegisters)).SetValue(transform, physicalRegisters);
		context.SetInstruction(IR.RemUnsigned32, result, dividend, divisor);
		var first = context.Node;

		Assert.Contains(Transforms.BaseIR.RemUnsigned32.Instance, Transforms.BaseIR.IRTransforms.List);
		Assert.Contains(Transforms.FixedRegisters.Div32.Instance, Transforms.FixedRegisters.FixedRegistersTransforms.List);
		Transforms.BaseIR.RemUnsigned32.Instance.Transform(context, transform);

		Assert.Same(X86.Mov32, first.Instruction);
		Assert.Same(Operand.Constant32_0, first.Operand1);
		var divide = first.Next;
		Assert.Same(X86.Div32, divide.Instruction);
		Assert.Same(dividend, divide.Operand1);
		Assert.Same(first.Result, divide.Operand2);
		Assert.Same(divisor, divide.Operand3);
		Assert.Same(result, divide.Result2);
		Assert.True(divide.Next.IsBlockEndInstruction);

		context = new Context(divide);
		var fixedRegisters = Transforms.FixedRegisters.Div32.Instance;
		Assert.True(fixedRegisters.Match(context, transform));
		fixedRegisters.Transform(context, transform);

		var nodes = new List<Node>();
		for (var node = first; !node.IsBlockEndInstruction; node = node.Next)
			if (!node.IsEmptyOrNop)
				nodes.Add(node);

		Assert.Equal(new[] { X86.Mov32, X86.Mov32, X86.Mov32, X86.Div32, X86.Mov32, X86.Mov32 }, nodes.Select(node => node.Instruction));
		var hardwareDivide = nodes[3];
		Assert.Equal(CPURegister.EAX, hardwareDivide.Result.Register);
		Assert.Equal(CPURegister.EDX, hardwareDivide.Result2.Register);
		Assert.Equal(CPURegister.EAX, hardwareDivide.Operand1.Register);
		Assert.Equal(CPURegister.EDX, hardwareDivide.Operand2.Register);
		Assert.Same(divisor, hardwareDivide.Operand3);
		Assert.Same(result, nodes[5].Result);
		Assert.Equal(CPURegister.EDX, nodes[5].Operand1.Register);

		var encodedDivide = new BasicBlocks().CreateBlock().AfterFirst;
		encodedDivide.SetInstruction2(X86.Div32, hardwareDivide.Result, hardwareDivide.Result2,
			hardwareDivide.Operand1, hardwareDivide.Operand2, physicalRegisters.Allocate32(CPURegister.ECX));
		using var stream = new MemoryStream();
		var encoder = new OpcodeEncoder(8);
		var linker = (MosaLinker)RuntimeHelpers.GetUninitializedObject(typeof(MosaLinker));
		_ = new CodeEmitter("test", linker, stream, encoder);
		encodedDivide.Instruction.Emit(encodedDivide, encoder);
		Assert.Equal(new byte[] { 0xF7, 0xF1 }, stream.ToArray());
	}
}
