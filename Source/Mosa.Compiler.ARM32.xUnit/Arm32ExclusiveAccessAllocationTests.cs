// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Reflection;
using System.Runtime.CompilerServices;
using Mosa.Compiler.Framework.RegisterAllocator;
using Xunit;
using ARM32Instructions = Mosa.Compiler.ARM32.ARM32;

namespace Mosa.Compiler.ARM32.xUnit;

public sealed class Arm32ExclusiveAccessAllocationTests
{
	[Fact]
	public void ExclusiveStoreStatusDoesNotOverlapInputs()
	{
		var blocks = new BasicBlocks();
		var entry = blocks.CreatePrologueBlock();
		var registers = new VirtualRegisters(true);
		var address = registers.Allocate32();
		var value = registers.Allocate32();
		var status = registers.Allocate32();
		var context = new Context(entry.AfterFirst);
		context.SetInstruction(ARM32Instructions.Mov, address, Operand.Constant32_1);
		context.AppendInstruction(ARM32Instructions.Mov, value, Operand.Constant32_2);
		context.AppendInstruction(ARM32Instructions.Strex, ConditionCode.Always, status, address, value);
		context.AppendInstruction(ARM32Instructions.Mov, registers.Allocate32(), status);
		var methodCompiler = CreateMethodCompiler(blocks, registers);
		var transform = CreateTransform(methodCompiler, blocks, registers);
		var allocator = new GreedyRegisterAllocator(transform, methodCompiler.StackFrame, (_, _) => null);
		var allocatorType = typeof(BaseRegisterAllocator);
		const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
		allocatorType.GetMethod("CreateExtendedBlocks", flags).Invoke(allocator, null);
		allocatorType.GetMethod("CollectInstructionData", flags).Invoke(allocator, null);
		allocatorType.GetMethod("CollectBlockInformation", flags).Invoke(allocator, null);
		allocatorType.GetMethod("UpdateRegisterPositions", flags).Invoke(allocator, null);
		allocatorType.GetMethod("ComputeLocalLiveSets", flags).Invoke(allocator, null);
		allocatorType.GetMethod("ComputeGlobalLiveSets", flags).Invoke(allocator, null);
		allocatorType.GetMethod("BuildLiveIntervals", flags).Invoke(allocator, null);

		var store = FindStore(entry);
		var storeSlot = new SlotIndex(store);
		var registersByOperand = (List<Register>)allocatorType.GetField("Registers", flags).GetValue(allocator);
		var statusRegister = registersByOperand.Single(register => register.RegisterOperand == status);
		var addressRegister = registersByOperand.Single(register => register.RegisterOperand == address);
		var valueRegister = registersByOperand.Single(register => register.RegisterOperand == value);
		Assert.Contains(statusRegister.LiveIntervals, interval => interval.Start == storeSlot);
		Assert.Contains(addressRegister.LiveIntervals, interval => interval.Start <= storeSlot && interval.End >= storeSlot);
		Assert.Contains(valueRegister.LiveIntervals, interval => interval.Start <= storeSlot && interval.End >= storeSlot);

		allocator.Start();

		store = FindStore(entry);
		Assert.NotEqual(store.Result.Register, store.Operand1.Register);
		Assert.NotEqual(store.Result.Register, store.Operand2.Register);
	}

	private static Node FindStore(BasicBlock block)
	{
		for (var node = block.AfterFirst; !node.IsBlockEndInstruction; node = node.Next)
			if (node.Instruction == ARM32Instructions.Strex)
				return node;
		throw new Xunit.Sdk.XunitException("Exclusive store not found");
	}

	private static MethodCompiler CreateMethodCompiler(BasicBlocks blocks, VirtualRegisters registers)
	{
		var methodCompiler = (MethodCompiler)RuntimeHelpers.GetUninitializedObject(typeof(MethodCompiler));
		var physicalRegisters = new PhysicalRegisters(true);
		Set(methodCompiler, "BasicBlocks", blocks);
		Set(methodCompiler, "VirtualRegisters", registers);
		Set(methodCompiler, "PhysicalRegisters", physicalRegisters);
		Set(methodCompiler, "LocalStack", new LocalStack(true));
		Set(methodCompiler, "Architecture", new Mosa.Compiler.ARM32.Architecture());
		Set(methodCompiler, "StackFrame", physicalRegisters.Allocate32(Mosa.Compiler.ARM32.CPURegister.FP));
		return methodCompiler;
	}

	private static Transform CreateTransform(MethodCompiler methodCompiler, BasicBlocks blocks, VirtualRegisters registers)
	{
		var transform = new Transform();
		Set(transform, "MethodCompiler", methodCompiler);
		Set(transform, "BasicBlocks", blocks);
		Set(transform, "VirtualRegisters", registers);
		Set(transform, "PhysicalRegisters", methodCompiler.PhysicalRegisters);
		Set(transform, "LocalStack", methodCompiler.LocalStack);
		var compiler = (Mosa.Compiler.Framework.Compiler)RuntimeHelpers.GetUninitializedObject(typeof(Mosa.Compiler.Framework.Compiler));
		Set(compiler, "Architecture", methodCompiler.Architecture);
		Set(transform, "Compiler", compiler);
		return transform;
	}

	private static void Set(object instance, string name, object value)
	{
		instance.GetType().GetField($"<{name}>k__BackingField", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(instance, value);
	}
}
