// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.Framework;
using Mosa.Compiler.Framework.Linker;
using Mosa.Compiler.MosaTypeSystem;

namespace Mosa.Compiler.x64.CompilerStages;

public sealed class LimineStage : BaseCompilerStage
{
	private const string FramebufferRequest = "$LimineFramebufferRequest";
	private MosaMethod entryMethod;
	private MosaMethod managedEntry;

	protected override void Setup()
	{
		entryMethod = Compiler.CreateLinkerMethod("LimineInit");
		var data = Compiler.GetMethodData(entryMethod);
		data.DoNotInline = true;
		data.StackFrameRequired = false;
		Linker.EntryPoint = Linker.GetSymbol(entryMethod.FullName);
		MethodScanner.MethodInvoked(entryMethod, entryMethod);

		var fallbackEntry = TypeSystem.GetMethod("Mosa.Kernel.BareMetal.x64.LimineBoot", "Initialize");
		managedEntry = SelectManagedEntry(TypeSystem.EntryPoint, fallbackEntry);
		var options = MosaSettings.OSBootOptions?.Split(',') ?? Array.Empty<string>();
		var scheduler = Array.Exists(options, option => option == "experimental-secondary-scheduler=1");
		var nova = managedEntry.DeclaringType?.FullName == "Mosa.BareMetal.Nova.x64.Boot";
		var smpDisabled = Array.Exists(options, option => option == "secondary-processors=0");
		var smpExplicitlyRequested = Array.Exists(options, option => option == "secondary-processors=1" || option == "experimental-secondary-processor-start=1");
		var smp = !smpDisabled && (managedEntry == fallbackEntry || nova || smpExplicitlyRequested);
		if (scheduler && !smpDisabled && managedEntry != fallbackEntry && !nova)
			throw new InvalidOperationException("The x64 secondary scheduler requires the standard kernel or Nova Limine entry point.");
		if (smp && managedEntry != fallbackEntry && !nova)
			throw new InvalidOperationException("x64 secondary-processors requires the standard Limine kernel entry point or Nova.");

		Compiler.GetMethodData(managedEntry).DoNotInline = true;
		MethodScanner.MethodInvoked(managedEntry, entryMethod);

		var request = Linker.DefineSymbol(FramebufferRequest, SectionKind.Data, 8, 248);
		var writer = new BinaryWriter(request.Stream);
		writer.Write(0xc7b1dd30df4c8b88UL);
		writer.Write(0x0a82e883a194f07bUL);
		writer.Write(0x9d5827dcd881dd75UL);
		writer.Write(0xa3148604f6fab11bUL);
		writer.Write(0UL);
		writer.Write(0UL);
		writer.Write(0xc7b1dd30df4c8b88UL);
		writer.Write(0x0a82e883a194f07bUL);
		writer.Write(0x67cf3d9d378a806fUL);
		writer.Write(0xe304acdfc50c3c62UL);
		writer.Write(0UL);
		writer.Write(0UL);
		writer.Write(0xc7b1dd30df4c8b88UL);
		writer.Write(0x0a82e883a194f07bUL);
		writer.Write(0x48dcf1cb8ad2b852UL);
		writer.Write(0x63984e959a98244bUL);
		writer.Write(0UL);
		writer.Write(0UL);
		writer.Write(0xc7b1dd30df4c8b88UL);
		writer.Write(0x0a82e883a194f07bUL);
		writer.Write(0xc5e77b6b397e7b43UL);
		writer.Write(0x27637845accdcf3cUL);
		writer.Write(0UL);
		writer.Write(0UL);
		writer.Write(smp ? 0xc7b1dd30df4c8b88UL : 0UL);
		writer.Write(smp ? 0x0a82e883a194f07bUL : 0UL);
		writer.Write(smp ? 0x95a67b819a1b857eUL : 0UL);
		writer.Write(smp ? 0xa0b61b723b6a73e0UL : 0UL);
		writer.Write(0UL);
		writer.Write(0UL);
		writer.Write(0UL);
	}

	private static MosaMethod SelectManagedEntry(MosaMethod applicationEntry, MosaMethod fallback)
	{
		var entryType = applicationEntry?.DeclaringType
			?? throw new InvalidOperationException("The x64 Limine image must have a managed application entry point.");
		MosaMethod selected = null;

		foreach (var method in entryType.Methods)
		{
			if (method.Name != "LimineInitialize")
				continue;

			if (selected != null)
				throw new InvalidOperationException($"{entryType.FullName} must not declare multiple LimineInitialize methods.");

			selected = method;
		}

		if (selected == null)
			return fallback ?? throw new InvalidOperationException("The x64 Limine fallback entry point is missing.");

		var signature = selected.Signature;
		if (!selected.IsStatic || selected.IsAbstract || selected.IsExternal || selected.IsInternal || selected.HasOpenGenericParams || entryType.HasOpenGenericParams
			|| signature?.ReturnType?.IsVoid != true || signature.Parameters.Count != 1 || signature.Parameters[0].ParameterType?.IsU8 != true)
		{
			throw new InvalidOperationException($"{entryType.FullName}::LimineInitialize must be a non-generic managed static method with signature void LimineInitialize(ulong request).");
		}

		return selected;
	}

	protected override void Finalization()
	{
		var blocks = new BasicBlocks();
		var methodCompiler = new MethodCompiler(Compiler, entryMethod, blocks, 0);
		methodCompiler.MethodData.DoNotInline = true;
		methodCompiler.HasPlatformInstructions = true;
		var transform = new Transform();
		transform.SetCompiler(Compiler);
		transform.SetMethodCompiler(methodCompiler);

		var context = new Context(blocks.CreatePrologueBlock());
		var requestAddress = transform.PhysicalRegisters.Allocate64(CPURegister.RAX);
		context.AppendInstruction(X64.Mov64, requestAddress, Operand.CreateLabel(FramebufferRequest, false));
		context.AppendInstruction(X64.Push64, null, requestAddress);
		context.AppendInstruction(X64.Call, null, Operand.CreateLabel(managedEntry, false));
		context.AppendInstruction(X64.Ret);
		Compiler.CompileMethod(transform);
	}
}
