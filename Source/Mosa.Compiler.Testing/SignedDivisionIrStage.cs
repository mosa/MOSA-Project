// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.Framework;

namespace Mosa.Compiler.Testing;

internal sealed class SignedDivisionIrStage(int divisor) : BaseMethodCompilerStage
{
	protected override void Run()
	{
		var prologue = BasicBlocks.CreatePrologueBlock();
		var body = BasicBlocks.CreateStartBlock();
		var epilogue = BasicBlocks.CreateEpilogueBlock();
		var start = new Context(prologue.AfterFirst);
		start.AppendInstruction(IR.Prologue);
		start.AppendInstruction(IR.Jmp, body);

		var registers = MethodCompiler.VirtualRegisters;
		var address = MethodCompiler.PhysicalRegisters.AllocateNativeInteger(Architecture.RegisterSet[0]);
		var dividend = registers.Allocate32();
		var result = registers.Allocate32();
		var context = new Context(body.AfterFirst);
		context.AppendInstruction(IR.Load32, dividend, address, Operand.Constant32_0);
		context.AppendInstruction(IR.DivSigned32, result, dividend, Operand.CreateConstant32(divisor));
		context.AppendInstruction(IR.Jmp, epilogue);

		var end = new Context(epilogue.AfterFirst);
		end.AppendInstruction(IR.SetReturn32, null, result);
		end.AppendInstruction(IR.Epilogue);
	}
}
