// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.Common.Exceptions;
using Mosa.Compiler.Framework;
using Mosa.Compiler.Framework.Linker;
using Mosa.Runtime.RISCV64;

namespace Mosa.Compiler.RISCV64.CompilerStages;

/// <summary>
/// Emits a minimal OpenSBI-compatible entry that establishes a valid stack before
/// entering the managed runtime. This is not a trap, scheduler, or SMP implementation.
/// </summary>
public sealed class RISCV64BootStage : BaseCompilerStage
{
	public const string InitialHeapSymbol = InitialLayout.HeapSymbol;
	public const uint InitialHeapSize = InitialLayout.HeapSize;

	protected override void Setup()
	{
		Linker.DefineSymbol(InitialHeapSymbol, SectionKind.BSS, InitialLayout.HeapAlignment, InitialHeapSize);

		if (TypeSystem.EntryPoint == null)
			return;

		var startUpType = TypeSystem.GetType("Mosa.Runtime.StartUp");
		var startApplication = startUpType.FindMethodByName("StartApplication");
		var initialize = startUpType.FindMethodByName("Initialize");
		Compiler.PlugSystem.CreatePlug(startApplication, TypeSystem.EntryPoint);
		Compiler.GetMethodData(startApplication).DoNotInline = true;
		Compiler.GetMethodData(initialize).DoNotInline = true;
		Compiler.GetMethodData(TypeSystem.EntryPoint).DoNotInline = true;
		MethodScanner.MethodInvoked(startApplication, startApplication);
		MethodScanner.MethodInvoked(initialize, initialize);
		MethodScanner.MethodInvoked(TypeSystem.EntryPoint, TypeSystem.EntryPoint);

		var dispatcher = TypeSystem.GetMethod("Mosa.Kernel.BareMetal.RISCV64.InterruptController", "Dispatch");
		if (dispatcher != null)
		{
			Compiler.GetMethodData(dispatcher).DoNotInline = true;
			MethodScanner.MethodInvoked(dispatcher, TypeSystem.EntryPoint);
			RISCV64TrapEntry.Emit(Linker, dispatcher.FullName);
		}

		var initialStack = MosaSettings.InitialStackLocation;
		if (initialStack <= 0)
			throw new CompilerException("RISC-V managed images require a positive Compiler.InitialStackAddress supplied by the platform memory map.");

		var symbol = Linker.DefineSymbol("_start", SectionKind.Text, 4, 0);
		var encoder = new OpcodeEncoder(32);
		var emitter = new CodeEmitter("_start", Linker, symbol.Stream, encoder);
		var registers = new PhysicalRegisters(false);
		var target = registers.Allocate64(CPURegister.T0);
		var initialization = new BasicBlocks().CreateBlock();
		EmitInitializationPrologue(initialization, registers, initialStack);
		for (var node = initialization.First.Next; !node.IsBlockEndInstruction; node = node.Next)
			if (!node.IsEmptyOrNop)
				node.Instruction.Emit(node, encoder);

		var loadAddress = new Node(RISCV64.LoadAddress, 1, 1)
		{
			Result = target,
			Operand1 = Operand.CreateLabel(initialize, false),
		};
		loadAddress.Instruction.Emit(loadAddress, encoder);
		var call = new Node(RISCV64.CallRegister, 1, 0) { Operand1 = target };
		call.Instruction.Emit(call, encoder);

		const int haltLabel = 1;
		emitter.Label(haltLabel);
		encoder.EmitRISCVJump(haltLabel, 0x0000006F);
		emitter.ResolvePatches(null);
		Linker.SetFirst(symbol);
		Linker.EntryPoint = symbol;
	}

	internal static void EmitInitializationPrologue(BasicBlock initialization, PhysicalRegisters registers, long initialStack)
	{
		var stackPointer = registers.Allocate64(CPURegister.SP);
		var stackFrame = registers.Allocate64(CPURegister.S0);
		var zero = registers.Allocate64(CPURegister.Zero);
		var scratch = registers.Allocate64(CPURegister.T0);
		var context = new Context(initialization.First);
		new Architecture().InsertMoveInstruction(context, scratch, Operand.CreateConstant64(0x2000));
		context.AppendInstruction(RISCV64.Csrrs, zero, scratch, Operand.CreateConstant64(0x100));
		new Architecture().InsertMoveInstruction(context, stackPointer, Operand.CreateConstant64((ulong)initialStack));
		context.AppendInstruction(RISCV64.Addi, stackPointer, stackPointer, Operand.CreateConstant64(-16));
		context.AppendInstruction(RISCV64.Sd, null, stackPointer, Operand.Constant64_0, zero);
		context.AppendInstruction(RISCV64.Sd, null, stackPointer, Operand.Constant64_8, zero);
		context.AppendInstruction(RISCV64.Addi, stackFrame, stackPointer, Operand.Constant64_0);
		context.AppendInstruction(RISCV64.Addi, stackPointer, stackPointer, Operand.CreateConstant64(-16));
		context.AppendInstruction(RISCV64.Sd, null, stackPointer, Operand.Constant64_0, stackFrame);
	}

	protected override void Finalization()
	{
		if (TypeSystem.EntryPoint == null || string.IsNullOrEmpty(MosaSettings.OutputFile))
			return;

		var initialStack = (ulong)MosaSettings.InitialStackLocation;
		const ulong reservedStackBytes = 32;
		if ((initialStack & (Architecture.StackAlignment - 1)) != 0 || initialStack < reservedStackBytes)
			throw new CompilerException("RISC-V initial stack must be aligned and contain the terminal frame and initialization argument.");

		var stackBottom = initialStack - reservedStackBytes;
		foreach (var section in Linker.Sections)
		{
			if (section.Size == 0)
				continue;

			var sectionStart = section.VirtualAddress;
			if (sectionStart > ulong.MaxValue - section.Size)
				throw new CompilerException($"RISC-V emitted {section.SectionKind} section exceeds the address space.");
			var sectionEnd = sectionStart + section.Size;
			if (sectionEnd > InitialLayout.KernelReservedEnd)
				throw new CompilerException($"RISC-V emitted {section.SectionKind} section exceeds the reserved kernel/BSS region ending at 0x{InitialLayout.KernelReservedEnd:X}.");
			if (stackBottom < sectionEnd && initialStack > sectionStart)
				throw new CompilerException($"RISC-V initial stack overlaps the emitted {section.SectionKind} section.");
		}
	}
}
