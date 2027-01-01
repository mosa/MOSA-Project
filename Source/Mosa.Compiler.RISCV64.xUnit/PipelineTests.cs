// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.Framework;
using Mosa.Compiler.Framework.Stages;
using Mosa.Compiler.Testing;
using Xunit;
using RV = Mosa.Compiler.RISCV64.RISCV64;

namespace Mosa.Compiler.RISCV64.xUnit;

public sealed class PipelineTests
{
	[Fact]
	public void ConstantArithmeticMethod_CompilesThroughFullPipeline()
	{
		using var harness = new CompilerHarness("RISCV64", new Architecture(), new ConstantIrStage());
		var code = harness.Compile("RISCV64ConstantArithmetic", types => types.I4);
		Assert.NotEmpty(code);
		Assert.Equal(0, code.Length % 4);
		Assert.Equal(0xFF010113u, BitConverter.ToUInt32(code, 0));
		Assert.Equal(0x00113423u, BitConverter.ToUInt32(code, 4));
		Assert.Equal(0x00813023u, BitConverter.ToUInt32(code, 8));
		Assert.Equal(0x00010413u, BitConverter.ToUInt32(code, 12));
		Assert.Equal(0x00008067u, BitConverter.ToUInt32(code, code.Length - 4));
		var instructions = harness.GetInstructions("RISCV64ConstantArithmetic");
		Assert.Contains(RV.Addiw, instructions);
		Assert.Contains(RV.Ret, instructions);
	}

	[Fact]
	public void FramelessReturn_CompilesWithoutStackAdjustment()
	{
		using var harness = new CompilerHarness("RISCV64", new Architecture(), new FramelessIrStage());
		var code = harness.Compile("RISCV64FramelessReturn", types => types.I4);
		Assert.Equal(new uint[] { 0x0040006Fu, 0x00100513u, 0x0005051Bu, 0x00008067u }, Words(code));
	}

	[Fact]
	public void ParameterLoad_UsesFrameRelativeArgumentSlot()
	{
		using var harness = new CompilerHarness("RISCV64", new Architecture(), new ParameterIrStage());
		var code = harness.Compile("RISCV64ParameterLoad", types => types.I4);
		Assert.Contains(RV.Lw, harness.GetInstructions("RISCV64ParameterLoad"));
		Assert.Contains(0x01042503u, Words(code));
	}

	private static uint[] Words(byte[] code)
	{
		var words = new uint[code.Length / 4];
		for (var index = 0; index < words.Length; index++)
			words[index] = BitConverter.ToUInt32(code, index * 4);
		return words;
	}

	private sealed class FramelessIrStage : BaseMethodCompilerStage
	{
		protected override void Run()
		{
			MethodCompiler.IsStackFrameRequired = false;
			var prologue = BasicBlocks.CreatePrologueBlock();
			var body = BasicBlocks.CreateStartBlock();
			var epilogue = BasicBlocks.CreateEpilogueBlock();
			var start = new Context(prologue.AfterFirst);
			start.AppendInstruction(IR.Prologue);
			start.AppendInstruction(IR.Jmp, body);
			var context = new Context(body.AfterFirst);
			context.AppendInstruction(IR.Jmp, epilogue);
			var end = new Context(epilogue.AfterFirst);
			end.AppendInstruction(IR.SetReturn32, null, Operand.CreateConstant32(1));
			end.AppendInstruction(IR.Epilogue);
		}
	}

	private sealed class ParameterIrStage : BaseMethodCompilerStage
	{
		protected override void Run()
		{
			var prologue = BasicBlocks.CreatePrologueBlock();
			var body = BasicBlocks.CreateStartBlock();
			var epilogue = BasicBlocks.CreateEpilogueBlock();
			var result = MethodCompiler.VirtualRegisters.Allocate32();
			var parameter = MethodCompiler.Parameters.Allocate(PrimitiveType.Int32, ElementType.I4, "value", 16, 4);
			var start = new Context(prologue.AfterFirst);
			start.AppendInstruction(IR.Prologue);
			start.AppendInstruction(IR.Jmp, body);
			var context = new Context(body.AfterFirst);
			context.AppendInstruction(IR.LoadParam32, result, parameter);
			context.AppendInstruction(IR.Jmp, epilogue);
			var end = new Context(epilogue.AfterFirst);
			end.AppendInstruction(IR.SetReturn32, null, result);
			end.AppendInstruction(IR.Epilogue);
		}
	}

	private sealed class ConstantIrStage : BaseMethodCompilerStage
	{
		protected override void Run()
		{
			var prologue = BasicBlocks.CreatePrologueBlock();
			var body = BasicBlocks.CreateStartBlock();
			var epilogue = BasicBlocks.CreateEpilogueBlock();
			var input = MethodCompiler.PhysicalRegisters.Allocate32(CPURegister.A0);
			var first = MethodCompiler.VirtualRegisters.Allocate32();
			var second = MethodCompiler.VirtualRegisters.Allocate32();
			var start = new Context(prologue.AfterFirst);
			start.AppendInstruction(IR.Prologue);
			start.AppendInstruction(IR.Jmp, body);
			var context = new Context(body.AfterFirst);
			context.AppendInstruction(IR.Add32, first, input, Operand.CreateConstant32(0x12345678));
			context.AppendInstruction(IR.Xor32, second, first, Operand.CreateConstant32(0xA5C39678));
			context.AppendInstruction(IR.Jmp, epilogue);
			var end = new Context(epilogue.AfterFirst);
			end.AppendInstruction(IR.SetReturn32, null, second);
			end.AppendInstruction(IR.Epilogue);
		}
	}
}
