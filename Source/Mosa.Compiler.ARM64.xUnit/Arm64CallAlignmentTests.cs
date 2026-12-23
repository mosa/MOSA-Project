// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Reflection;
using System.Runtime.CompilerServices;
using Mosa.Compiler.Framework.Transforms.Call;
using Xunit;

namespace Mosa.Compiler.ARM64.xUnit;

public sealed class Arm64CallAlignmentTests
{
	[Fact]
	public void OutgoingArguments_PadReservationWithoutShiftingParameterSlots()
	{
		var transform = CreateTransform(out var stackPointer);
		var registers = new VirtualRegisters(false);
		var argument = registers.Allocate32();
		var target = Operand.CreateLabel("target", false);
		var block = new BasicBlocks().CreateBlock();
		var context = new Context(block.AfterFirst);
		context.Empty();

		BasePlugTransform.MakeCall(transform, context, target, null, new List<Operand> { argument });

		var instructions = EnumerateInstructions(block).ToArray();
		Assert.Equal(new BaseInstruction[] { IR.Sub64, IR.Store32, IR.CallDirect, IR.Add64 }, instructions.Select(node => node.Instruction).ToArray());
		Assert.Equal(16u, instructions[0].Operand2.ConstantUnsigned32);
		Assert.Same(stackPointer, instructions[0].Operand1);
		Assert.Equal(0u, instructions[1].Operand2.ConstantUnsigned32);
		Assert.Same(argument, instructions[1].Operand3);
		Assert.Same(target, instructions[2].Operand1);
		Assert.Equal(16u, instructions[3].Operand2.ConstantUnsigned32);
		Assert.Equal(16u, transform.Architecture.StackAlignment);
		Assert.Equal(16, transform.Architecture.OffsetOfFirstParameter);
	}

	private static Transform CreateTransform(out Operand stackPointer)
	{
		var architecture = new Architecture();
		var compiler = (Mosa.Compiler.Framework.Compiler)RuntimeHelpers.GetUninitializedObject(typeof(Mosa.Compiler.Framework.Compiler));
		SetProperty(compiler, "Architecture", architecture);
		var physical = new PhysicalRegisters(false);
		stackPointer = physical.Allocate64(CPURegister.SP);
		var method = (MethodCompiler)RuntimeHelpers.GetUninitializedObject(typeof(MethodCompiler));
		SetProperty(method, "StackPointer", stackPointer);
		SetProperty(method, "Is32BitPlatform", false);
		var transform = new Transform();
		SetProperty(transform, "Compiler", compiler);
		SetProperty(transform, "MethodCompiler", method);
		SetProperty(transform, "Is32BitPlatform", false);
		SetProperty(transform, "SubInstruction", IR.Sub64);
		SetProperty(transform, "AddInstruction", IR.Add64);
		return transform;
	}

	private static IEnumerable<Node> EnumerateInstructions(BasicBlock block)
	{
		for (var node = block.AfterFirst; !node.IsBlockEndInstruction; node = node.Next)
			if (!node.IsEmpty)
				yield return node;
	}

	private static void SetProperty(object instance, string name, object value)
	{
		instance.GetType().GetField($"<{name}>k__BackingField", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(instance, value);
	}
}
