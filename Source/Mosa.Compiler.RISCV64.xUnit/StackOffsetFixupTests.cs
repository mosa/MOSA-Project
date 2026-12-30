// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Reflection;
using System.Runtime.CompilerServices;
using Mosa.Compiler.Framework;
using Mosa.Compiler.RISCV64.Stages;
using Xunit;
using RV = Mosa.Compiler.RISCV64.RISCV64;
using Register = Mosa.Compiler.RISCV64.CPURegister;

namespace Mosa.Compiler.RISCV64.xUnit;

public sealed class StackOffsetFixupTests
{
	[Fact]
	public void LargeResolvedConstantOffset_UsesReservedScratchAddress()
	{
		var blocks = new BasicBlocks();
		var block = blocks.CreateBlock();
		var registers = new PhysicalRegisters(false);
		var frame = registers.Allocate64(Register.S0);
		var zero = registers.Allocate64(Register.Zero);
		var context = new Context(block.AfterFirst);
		context.SetInstruction(RV.Sd, null, frame, Operand.CreateConstant64(-2056), zero);
		var store = context.Node;

		RunFixup(blocks, registers);

		Assert.Same(Register.T0, store.Operand1.Register);
		Assert.Equal(0UL, store.Operand2.ConstantUnsigned64);
		var address = store.Previous;
		Assert.Same(RV.Add, address.Instruction);
		Assert.Same(frame, address.Operand1);
		Assert.Same(store.Operand1.Register, address.Result.Register);
		Assert.Same(store.Operand1.Register, address.Operand2.Register);
		Assert.Same(RV.Addi, address.Previous.Instruction);
		Assert.Equal(2040L, address.Previous.Operand2.ConstantSigned64);
	}

	[Fact]
	public void LargeStackOffset_RetainsSlotIdentity()
	{
		var blocks = new BasicBlocks();
		var block = blocks.CreateBlock();
		var slot = new LocalStack(false).Allocate64();
		slot.Offset = -4096;
		SetResolved(slot);
		var registers = new PhysicalRegisters(false);
		var frame = registers.Allocate64(Register.S0);
		var value = registers.Allocate64(Register.A0);
		var context = new Context(block.AfterFirst);
		context.SetInstruction(RV.Sd, null, frame, slot, value);
		var store = context.Node;

		RunFixup(blocks, registers);

		Assert.Same(Register.T0, store.Operand1.Register);
		Assert.Equal(0UL, store.Operand2.ConstantUnsigned64);
		Assert.Contains(slot, store.StackSlots);
	}

	private static void RunFixup(BasicBlocks blocks, PhysicalRegisters registers)
	{
		var method = (MethodCompiler)RuntimeHelpers.GetUninitializedObject(typeof(MethodCompiler));
		SetProperty(method, "Architecture", new Architecture());
		SetProperty(method, "PhysicalRegisters", registers);
		var stage = new StackOffsetFixupStage();
		typeof(BaseMethodCompilerStage).GetProperty("Architecture", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(stage, new Architecture());
		typeof(BaseMethodCompilerStage).GetProperty("MethodCompiler", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(stage, method);
		typeof(BaseMethodCompilerStage).GetProperty("BasicBlocks", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(stage, blocks);
		typeof(StackOffsetFixupStage).GetMethod("Run", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(stage, null);
	}

	private static void SetProperty(object instance, string name, object value)
	{
		instance.GetType().GetField($"<{name}>k__BackingField", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(instance, value);
	}

	private static void SetResolved(Operand operand)
	{
		typeof(Operand).GetProperty(nameof(Operand.IsResolved)).SetValue(operand, true);
	}
}
