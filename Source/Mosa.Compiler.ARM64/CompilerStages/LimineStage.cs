// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System;
using Mosa.Compiler.Framework;
using Mosa.Compiler.Framework.CompilerStages;
using Mosa.Compiler.Framework.Linker;
using Mosa.Compiler.MosaTypeSystem;
using Mosa.Compiler.ARM64.Intrinsic;

namespace Mosa.Compiler.ARM64.CompilerStages;

public sealed class LimineStage : BaseCompilerStage
{
	private const string FramebufferRequest = "$LimineFramebufferRequest";
	private MosaMethod entryMethod;
	private MosaMethod framebufferInitializer;
	private MosaMethod smpInitializer;
	private MosaMethod exceptionHandler;
	private MosaMethod managedEntry;

	protected override void Setup()
	{
		entryMethod = Compiler.CreateLinkerMethod("LimineInit");
		var data = Compiler.GetMethodData(entryMethod);
		data.DoNotInline = true;
		data.StackFrameRequired = false;
		Linker.EntryPoint = Linker.GetSymbol(entryMethod.FullName);
		MethodScanner.MethodInvoked(entryMethod, entryMethod);

		framebufferInitializer = TypeSystem.GetMethod("Mosa.Kernel.BareMetal.ARM64.SecondaryProcessors", "InitializeFramebufferResponse")
			?? throw new InvalidOperationException("The ARM64 Limine framebuffer initializer is missing.");
		smpInitializer = TypeSystem.GetMethod("Mosa.Kernel.BareMetal.ARM64.SecondaryProcessors", "InitializeSmpResponse")
			?? throw new InvalidOperationException("The ARM64 Limine SMP initializer is missing.");
		exceptionHandler = TypeSystem.GetMethod("Mosa.Kernel.BareMetal.ARM64.InterruptController", "Dispatch")
			?? throw new InvalidOperationException("The ARM64 exception dispatcher is missing.");
		managedEntry = SelectManagedEntry(TypeSystem.EntryPoint);

		Compiler.GetMethodData(framebufferInitializer).DoNotInline = true;
		Compiler.GetMethodData(smpInitializer).DoNotInline = true;
		Compiler.GetMethodData(exceptionHandler).DoNotInline = true;
		Compiler.GetMethodData(managedEntry).DoNotInline = true;
		MethodScanner.MethodInvoked(framebufferInitializer, entryMethod);
		MethodScanner.MethodInvoked(smpInitializer, entryMethod);
		MethodScanner.MethodInvoked(exceptionHandler, entryMethod);
		MethodScanner.MethodInvoked(managedEntry, entryMethod);
		ExceptionVectorTable.Emit(Linker, NativePatchType, exceptionHandler.FullName);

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
		var options = MosaSettings.OSBootOptions?.Split(',') ?? Array.Empty<string>();
		var smp = !Array.Exists(options, option => option == "secondary-processors=0");
		writer.Write(smp ? 0xc7b1dd30df4c8b88UL : 0UL);
		writer.Write(smp ? 0x0a82e883a194f07bUL : 0UL);
		writer.Write(smp ? 0x95a67b819a1b857eUL : 0UL);
		writer.Write(smp ? 0xa0b61b723b6a73e0UL : 0UL);
		writer.Write(0UL);
		writer.Write(0UL);
		writer.Write(0UL);
	}

	private static MosaMethod SelectManagedEntry(MosaMethod applicationEntry)
	{
		var entryType = applicationEntry?.DeclaringType
			?? throw new InvalidOperationException("An ARM64 UEFI image must have a managed application entry point.");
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
			throw new InvalidOperationException($"{entryType.FullName} must declare static void LimineInitialize(ulong request) for ARM64 UEFI; the ARM64 kernel boot and memory-map path is not yet implemented.");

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
		var requestAddress = transform.PhysicalRegisters.Allocate64(CPURegister.R0);
		var targetAddress = transform.PhysicalRegisters.Allocate64(CPURegister.R16);
		var stack = transform.PhysicalRegisters.Allocate64(CPURegister.SP);

		AppendAddress(context, requestAddress, ExceptionVectorTable.SymbolName);
		IntrinsicMethods.WriteVectorBase(context, requestAddress);

		context.AppendInstruction(ARM64.Sub64, stack, stack, Operand.CreateConstant64(16));
		AppendAddress(context, requestAddress, FramebufferRequest);
		AppendRequestCalls(context, requestAddress, targetAddress, stack, framebufferInitializer.FullName, smpInitializer.FullName, managedEntry.FullName);
		var halt = blocks.CreateBlock();
		context.AppendInstruction(ARM64.B, halt);
		new Context(halt).AppendInstruction(ARM64.B, halt);

		Compiler.CompileMethod(transform);
	}

	private static void AppendRequestCalls(Context context, Operand requestAddress, Operand targetAddress, Operand stack, string framebuffer, string smp, string entry)
	{
		// Offset 0 is the managed argument slot; preserve the request separately across calls.
		context.AppendInstruction(ARM64.Str64, null, stack, Operand.CreateConstant64(8), requestAddress);
		AppendRequestCall(context, requestAddress, targetAddress, stack, framebuffer);
		AppendRequestCall(context, requestAddress, targetAddress, stack, smp);
		AppendRequestCall(context, requestAddress, targetAddress, stack, entry);
	}

	private static void AppendRequestCall(Context context, Operand requestAddress, Operand targetAddress, Operand stack, string method)
	{
		context.AppendInstruction(ARM64.Ldr64, requestAddress, stack, Operand.CreateConstant64(8));
		context.AppendInstruction(ARM64.Str64, null, stack, Operand.Constant64_0, requestAddress);
		AppendAddress(context, targetAddress, method);
		context.AppendInstruction(ARM64.Blr, null, targetAddress);
	}

	private static void AppendAddress(Context context, Operand register, string symbolName)
	{
		context.AppendInstruction(ARM64.Movw64, register, Operand.CreateLabel(symbolName, false));
		context.AppendInstruction(ARM64.Movt64, register, register, Operand.CreateLabel(symbolName, false));
		context.AppendInstruction(ARM64.Movt64Lsl32, register, register, Operand.CreateLabel(symbolName, false));
		context.AppendInstruction(ARM64.Movt64Lsl48, register, register, Operand.CreateLabel(symbolName, false));
	}
}
