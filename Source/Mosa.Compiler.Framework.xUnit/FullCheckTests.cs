// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Reflection;
using System.Runtime.CompilerServices;
using Mosa.Compiler.Common.Exceptions;
using Mosa.Compiler.Framework.Stages;
using Xunit;

namespace Mosa.Compiler.Framework.xUnit;

public class FullCheckTests
{
	[Fact]
	public void RejectsPhiWithNonPredecessorSource()
	{
		var blocks = new BasicBlocks();
		var block = blocks.CreateBlock();
		var unrelated = blocks.CreateBlock();
		var registers = new VirtualRegisters(true);
		var phi = block.AfterFirst;
		phi.SetInstruction(IR.Phi32, registers.Allocate32(), Operand.Constant32_1, Operand.Constant32_0);
		phi.PhiBlocks = new List<BasicBlock> { unrelated, unrelated };

		var exception = Assert.Throws<CompilerException>(() => CreateStage(blocks, registers).FullCheck(false));
		Assert.Contains("PHI consistency", exception.Message);
	}

	[Fact]
	public void RejectsInstructionWithIncorrectOperandCount()
	{
		var blocks = new BasicBlocks();
		var block = blocks.CreateBlock();
		var registers = new VirtualRegisters(true);
		var node = block.AfterFirst;
		node.SetInstruction(IR.Move32, registers.Allocate32(), Operand.Constant32_1);
		node.Instruction = IR.Add32;

		var exception = Assert.Throws<CompilerException>(() => CreateStage(blocks, registers).FullCheck(false));
		Assert.Contains("operands", exception.Message);
	}

	[Fact]
	public void AcceptsValidInstructions()
	{
		var blocks = new BasicBlocks();
		var registers = new VirtualRegisters(true);
		blocks.CreateBlock().AfterFirst.SetInstruction(IR.Move32, registers.Allocate32(), Operand.Constant32_1);

		Assert.True(CreateStage(blocks, registers).FullCheck(false));
	}

	private static OptimizationStage CreateStage(BasicBlocks blocks, VirtualRegisters registers)
	{
		var compiler = (MethodCompiler)RuntimeHelpers.GetUninitializedObject(typeof(MethodCompiler));
		typeof(MethodCompiler).GetField("<VirtualRegisters>k__BackingField", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(compiler, registers);
		var stage = new OptimizationStage(false);
		typeof(BaseMethodCompilerStage).GetProperty("MethodCompiler", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(stage, compiler);
		typeof(BaseMethodCompilerStage).GetProperty("BasicBlocks", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(stage, blocks);
		return stage;
	}
}
