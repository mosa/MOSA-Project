// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.Framework;
using Mosa.Compiler.Framework.Linker;
using Mosa.Compiler.Framework.Linker.Elf;
using Mosa.Compiler.MosaTypeSystem;
using Mosa.Runtime;

namespace Mosa.Compiler.x86.CompilerStages;

/// <summary>
/// Emits an x86 PVH entry and its Xen physical 32-bit ELF note.
/// </summary>
public sealed class PvhStage : BaseCompilerStage
{
	private const string EntrySymbolName = "$X86PvhEntry$";
	private const string NoteSymbolName = "$X86PvhNote$";

	private MosaMethod entryMethod;
	private LinkerSymbol entrySymbol;
	private bool finalized;

	protected override void Setup()
	{
		if (MosaSettings.LinkerFormat != "elf64")
			throw new System.NotSupportedException("PVH requires ELF64");

		entryMethod = Compiler.CreateLinkerMethod("PvhInit");
		var methodData = Compiler.GetMethodData(entryMethod);
		methodData.DoNotInline = true;
		methodData.StackFrameRequired = false;

		entrySymbol = Linker.GetSymbol(entryMethod.FullName);
		Linker.EntryPoint = entrySymbol;
		MethodScanner.MethodInvoked(entryMethod, entryMethod);

		var initializeMethod = TypeSystem.GetMethod("Mosa.Runtime.StartUp", "Initialize");
		Compiler.GetMethodData(initializeMethod).DoNotInline = true;
		MethodScanner.MethodInvoked(initializeMethod, entryMethod);
	}

	protected override void Finalization()
	{
		if (finalized)
			return;

		CreateEntryMethod();
		PvhElfNote.Define(Linker, NoteSymbolName, entrySymbol);
		finalized = true;
	}

	private void CreateEntryMethod()
	{
		var basicBlocks = new BasicBlocks();
		var methodCompiler = new MethodCompiler(Compiler, entryMethod, basicBlocks, 0);
		methodCompiler.MethodData.DoNotInline = true;
		methodCompiler.HasPlatformInstructions = true;

		var transform = new Transform();
		transform.SetCompiler(Compiler);
		transform.SetMethodCompiler(methodCompiler);

		var initializeMethod = TypeSystem.GetMethod("Mosa.Runtime.StartUp", "Initialize");
		var entryPoint = Operand.CreateLabel(initializeMethod, Architecture.Is32BitPlatform);
		var eax = transform.PhysicalRegisters.Allocate32(CPURegister.EAX);
		var ebp = transform.PhysicalRegisters.Allocate32(CPURegister.EBP);
		var esp = transform.PhysicalRegisters.Allocate32(CPURegister.ESP);
		var stackLocation = Operand.CreateConstant32(MosaSettings.InitialStackLocation);
		var context = new Context(basicBlocks.CreatePrologueBlock());

		// QEMU leaves the MB1 magic in EAX on its PVH path; use a private marker.
		context.AppendInstruction(X86.Mov32, eax, Operand.CreateConstant32(BootProtocolMarker.Pvh));
		// PVH enters with EBX = hvm_start_info and no usable stack. Preserve EBX
		// in the same PUSHAD frame used by the existing x86 platform setup.
		context.AppendInstruction(X86.Mov32, esp, stackLocation);
		context.AppendInstruction(X86.Push32, null, Operand.Constant32_0);
		context.AppendInstruction(X86.Push32, null, Operand.Constant32_0);
		context.AppendInstruction(X86.Mov32, ebp, esp);
		context.AppendInstruction(X86.Pushad);
		context.AppendInstruction(X86.Push32, null, ebp);
		context.AppendInstruction(X86.Call, null, entryPoint);
		context.AppendInstruction(X86.Ret);

		Compiler.CompileMethod(transform);
	}
}
