// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Reflection;
using System.Runtime.CompilerServices;
using Mosa.Compiler.Framework;
using Mosa.Compiler.Framework.Linker;
using Mosa.Compiler.RISCV64.Stages;
using Mosa.Utility.Configuration;
using Xunit;
using RV = Mosa.Compiler.RISCV64.RISCV64;
using Register = Mosa.Compiler.RISCV64.CPURegister;

namespace Mosa.Compiler.RISCV64.xUnit;

public sealed class LongBranchStageTests
{
	[Fact]
	public void ShortConditionalBranch_RemainsUnchanged()
	{
		var blocks = new BasicBlocks();
		var first = blocks.CreateBlock();
		var target = blocks.CreateBlock();
		var fallThrough = blocks.CreateBlock();
		var registers = new PhysicalRegisters(false);
		var left = registers.Allocate64(Register.A0);
		var right = registers.Allocate64(Register.A1);
		var context = new Context(first.AfterFirst);
		context.SetInstruction(RV.Bne, null, left, right, null);
		context.AddBranchTarget(target);

		LongBranchStage.Expand(blocks);

		var node = first.First.Next;
		Assert.Same(RV.Bne, node.Instruction);
		Assert.Same(target, node.BranchTarget1);
		Assert.True(node.Next.IsBlockEndInstruction);
	}

	[Fact]
	public void LongConditionalBranch_UsesInverseFallThroughAndJump()
	{
		AssertInverse(RV.Beq, RV.Bne);
		AssertInverse(RV.Bne, RV.Beq);
		AssertInverse(RV.Blt, RV.Bge);
		AssertInverse(RV.Bge, RV.Blt);
		AssertInverse(RV.Bltu, RV.Bgeu);
		AssertInverse(RV.Bgeu, RV.Bltu);
	}

	private static void AssertInverse(BaseInstruction instruction, BaseInstruction expectedInverse)
	{
		var blocks = new BasicBlocks();
		var first = blocks.CreateBlock();
		var fallThrough = blocks.CreateBlock();
		var padding = blocks.CreateBlock();
		var target = blocks.CreateBlock();
		var registers = new PhysicalRegisters(false);
		var left = registers.Allocate64(Register.A0);
		var right = registers.Allocate64(Register.A1);
		var context = new Context(first.AfterFirst);
		context.SetInstruction(instruction, null, left, right, null);
		context.AddBranchTarget(target);
		AddPadding(padding, 1025, registers);

		LongBranchStage.Expand(blocks);

		var branch = first.First.Next;
		Assert.Same(expectedInverse, branch.Instruction);
		Assert.Equal(0, branch.ResultCount);
		Assert.Same(left, branch.Operand1);
		Assert.Same(right, branch.Operand2);
		Assert.Same(fallThrough, branch.BranchTarget1);
		var jump = branch.Next;
		Assert.Same(RV.J, jump.Instruction);
		Assert.Same(target, jump.BranchTarget1);
	}

	[Fact]
	public void LongConditionalBranch_UsesExplicitFollowingJumpAsFallThrough()
	{
		var blocks = new BasicBlocks();
		var first = blocks.CreateBlock();
		var physicalNext = blocks.CreateBlock();
		var explicitFallThrough = blocks.CreateBlock();
		var padding = blocks.CreateBlock();
		var target = blocks.CreateBlock();
		var registers = new PhysicalRegisters(false);
		var left = registers.Allocate64(Register.A0);
		var right = registers.Allocate64(Register.A1);
		var context = new Context(first.AfterFirst);
		context.SetInstruction(RV.Bne, null, left, right, null);
		context.AddBranchTarget(target);
		context.AppendInstruction(RV.J, explicitFallThrough);
		AddPadding(padding, 1025, registers);

		LongBranchStage.Expand(blocks);

		var branch = first.First.Next;
		Assert.Same(RV.Beq, branch.Instruction);
		Assert.Same(explicitFallThrough, branch.BranchTarget1);
		Assert.Same(RV.J, branch.Next.Instruction);
		Assert.Same(target, branch.Next.BranchTarget1);
	}

	[Fact]
	public void Expansion_RechecksBranchesWhoseDisplacementGrows()
	{
		var blocks = new BasicBlocks();
		var first = blocks.CreateBlock();
		var second = blocks.CreateBlock();
		var fallThrough = blocks.CreateBlock();
		var padding = blocks.CreateBlock();
		var target = blocks.CreateBlock();
		var registers = new PhysicalRegisters(false);
		var left = registers.Allocate64(Register.A0);
		var right = registers.Allocate64(Register.A1);
		var firstContext = new Context(first.AfterFirst);
		firstContext.SetInstruction(RV.Beq, null, left, right, null);
		firstContext.AddBranchTarget(target);
		var secondContext = new Context(second.AfterFirst);
		secondContext.SetInstruction(RV.Bne, null, left, right, null);
		secondContext.AddBranchTarget(target);
		AddPadding(padding, 1023, registers);

		LongBranchStage.Expand(blocks);

		Assert.Same(RV.Bne, first.First.Next.Instruction);
		Assert.Same(RV.J, first.First.Next.Next.Instruction);
		Assert.Same(RV.Beq, second.First.Next.Instruction);
		Assert.Same(RV.J, second.First.Next.Next.Instruction);
	}

	[Fact]
	public void OutOfRangeJump_UsesLoadedAddressAndIndirectJump()
	{
		var blocks = new BasicBlocks();
		var first = blocks.CreateBlock();
		var padding = blocks.CreateBlock();
		var target = blocks.CreateBlock();
		var registers = new PhysicalRegisters(false);
		var context = new Context(first.AfterFirst);
		context.SetInstruction(RV.J, target);
		AddPadding(padding, 262145, registers);

		LongBranchStage.Expand(blocks);

		var address = first.First.Next;
		Assert.Same(RV.LoadAddress, address.Instruction);
		Assert.Same(target, address.BranchTarget1);
		Assert.Equal(Register.T0, address.Result.Register);
		var jump = address.Next;
		Assert.Same(RV.Jalr, jump.Instruction);
		Assert.Equal(Register.Zero, jump.Result.Register);
		Assert.Equal(Register.T0, jump.Operand1.Register);
		Assert.Equal(0UL, jump.Operand2.ConstantUnsigned64);
	}

	[Fact]
	public void LongJump_EmitsAndResolvesBeyondJalRange()
	{
		var blocks = new BasicBlocks();
		var first = blocks.CreateBlock();
		var padding = blocks.CreateBlock();
		var target = blocks.CreateBlock();
		var registers = new PhysicalRegisters(false);
		var context = new Context(first.AfterFirst);
		context.SetInstruction(RV.J, target);
		AddPadding(padding, 262145, registers);
		LongBranchStage.Expand(blocks);

		var compiler = (Framework.Compiler)RuntimeHelpers.GetUninitializedObject(typeof(Framework.Compiler));
		var settings = new MosaSettings();
		settings.SetDefaultSettings();
		settings.BaseAddress = 0x1000;
		settings.LinkerFormat = "elf64";
		SetProperty(compiler, "MosaSettings", settings);
		SetProperty(compiler, "Architecture", new Architecture());
		SetProperty(compiler, "LockMonitor", new LockMonitor(compiler));
		var linker = new MosaLinker(compiler);
		var code = linker.DefineSymbol("code", SectionKind.Text, 4, 0);
		var encoder = new OpcodeEncoder(32);
		var emitter = new CodeEmitter("code", linker, code.Stream, encoder);
		foreach (var block in blocks)
		{
			emitter.Label(block.Label);
			for (var node = block.First.Next; !node.IsBlockEndInstruction; node = node.Next)
				if (!node.IsEmptyOrNop)
					node.Instruction.Emit(node, encoder);
		}
		emitter.ResolvePatches(null);
		var bytes = ((MemoryStream)code.Stream).ToArray();
		Assert.Equal(0x00000297u, BitConverter.ToUInt32(bytes, 0) & 0x00000FFFu);
		Assert.Equal(0x00028293u, BitConverter.ToUInt32(bytes, 4) & 0x000FFFFFu);
		Assert.Equal(0x00028067u, BitConverter.ToUInt32(bytes, 8));
		var upper = (int)BitConverter.ToUInt32(bytes, 0) >> 12;
		var lower = (int)BitConverter.ToUInt32(bytes, 4) >> 20;
		var targetOffset = (upper << 12) + lower;
		Assert.Equal(bytes.Length, targetOffset);
	}

	private static void SetProperty(object instance, string name, object value)
	{
		instance.GetType().GetField($"<{name}>k__BackingField", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(instance, value);
	}

	private static void AddPadding(BasicBlock block, int count, PhysicalRegisters registers)
	{
		var context = new Context(block.AfterFirst);
		var result = registers.Allocate64(Register.A2);
		var zero = registers.Allocate64(Register.Zero);
		for (var index = 0; index < count; index++)
			context.AppendInstruction(RV.Addi, result, zero, Operand.Constant64_0);
	}
}
