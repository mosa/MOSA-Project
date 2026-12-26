// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Reflection;
using Mosa.Compiler.ARM32.Instructions;
using Xunit;
using A32 = Mosa.Compiler.ARM32.ARM32;

namespace Mosa.Compiler.ARM32.xUnit;

public class IntrinsicNamingTests
{
	[Fact]
	public void CpsrIntrinsicsUseTheControlFieldMask()
	{
		var registers = new VirtualRegisters(true);
		var result = registers.Allocate32();
		var value = registers.Allocate32();
		var block = new BasicBlocks().CreateBlock();
		var context = new Context(block.AfterFirst);
		context.SetInstruction(IR.IntrinsicMethodCall, result);

		Invoke("MrsCpsr", context);
		Assert.Same(A32.Mrs, context.Instruction);
		Assert.Same(result, context.Result);
		Assert.True(context.Operand1.IsConstantZero);

		context.SetInstruction(IR.IntrinsicMethodCall, null, value);
		Invoke("MsrCpsrControl", context);
		Assert.Same(A32.Msr, context.Instruction);
		Assert.True(context.Operand1.IsConstantZero);
		Assert.True(context.Operand2.IsConstantOne);
		Assert.Same(value, context.Operand3);
	}

	[Fact]
	public void VSqrtIntrinsicUsesVSqrtInstruction()
	{
		var registers = new VirtualRegisters(true);
		var result = registers.AllocateR8();
		var input = registers.AllocateR8();
		var context = new Context(new BasicBlocks().CreateBlock().AfterFirst);
		context.SetInstruction(IR.IntrinsicMethodCall, result, input);

		Invoke("VSqrt", context);
		Assert.Same(A32.VSqrt, context.Instruction);
		Assert.Same(result, context.Result);
		Assert.Same(input, context.Operand1);
	}

	private static void Invoke(string name, Context context)
	{
		var type = typeof(A32).Assembly.GetType("Mosa.Compiler.ARM32.Intrinsic.IntrinsicMethods");
		var handler = type.GetMethod(name, BindingFlags.NonPublic | BindingFlags.Static);
		var attribute = handler.GetCustomAttribute<IntrinsicMethodAttribute>();

		Assert.Equal("Mosa.Compiler.ARM32.Intrinsic::" + name, attribute.Target);
		handler.Invoke(null, [context, new Transform()]);
	}
}
