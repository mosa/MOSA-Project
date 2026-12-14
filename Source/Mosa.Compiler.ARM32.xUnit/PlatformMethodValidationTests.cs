// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Reflection;
using Mosa.Compiler.Common.Exceptions;
using Xunit;

namespace Mosa.Compiler.ARM32.xUnit;

public class PlatformMethodValidationTests
{
	[Fact]
	public void AcceptsAllocatedNativeInstructions()
	{
		var blocks = new BasicBlocks();
		var entry = blocks.CreatePrologueBlock();
		var target = blocks.CreateBlock();
		var register = new PhysicalRegisters(true).Allocate32(CPURegister.R0);
		var context = new Context(entry);
		context.AppendInstruction(ARM32.Mov, register, Operand.Constant32_0);
		context.AppendInstruction(ARM32.B, ConditionCode.Always, target);

		Validate(blocks);
	}

	[Fact]
	public void RejectsIrInstructions()
	{
		var blocks = new BasicBlocks();
		new Context(blocks.CreatePrologueBlock()).AppendInstruction(IR.Jmp, blocks.CreateBlock());

		var error = Assert.Throws<TargetInvocationException>(() => Validate(blocks));
		Assert.IsType<CompilerException>(error.InnerException);
		Assert.Contains("Expected a platform instruction", error.InnerException.Message);
	}

	[Fact]
	public void RejectsUnallocatedRegisters()
	{
		var blocks = new BasicBlocks();
		var register = new VirtualRegisters(true).Allocate32();
		new Context(blocks.CreatePrologueBlock()).AppendInstruction(ARM32.Mov, register, Operand.Constant32_0);

		var error = Assert.Throws<TargetInvocationException>(() => Validate(blocks));
		Assert.IsType<CompilerException>(error.InnerException);
		Assert.Contains("require allocated operands", error.InnerException.Message);
	}

	private static void Validate(BasicBlocks blocks)
	{
		typeof(Framework.Compiler).GetMethod("ValidatePlatformMethod", BindingFlags.Static | BindingFlags.NonPublic).Invoke(null, [blocks]);
	}
}
