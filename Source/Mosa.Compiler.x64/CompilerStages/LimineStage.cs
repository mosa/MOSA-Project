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

		var isUnitTest = string.Equals(Path.GetFileName(MosaSettings.SourceFiles[0]), "Mosa.UnitTests.BareMetal.x64.dll", StringComparison.OrdinalIgnoreCase);
		var isCoolWorld = string.Equals(Path.GetFileName(MosaSettings.SourceFiles[0]), "Mosa.BareMetal.CoolWorld.x64.dll", StringComparison.OrdinalIgnoreCase);
		var entryType = isUnitTest ? "Mosa.UnitTests.BareMetal.x64.Boot" : isCoolWorld ? "Mosa.BareMetal.CoolWorld.x64.Boot" : "Mosa.Kernel.BareMetal.x64.LimineBoot";
		managedEntry = TypeSystem.GetMethod(entryType, "Initialize");
		if (managedEntry == null)
			throw new InvalidOperationException($"The selected x64 kernel does not provide the Limine managed entry point {entryType}::Initialize.");
		Compiler.GetMethodData(managedEntry).DoNotInline = true;
		MethodScanner.MethodInvoked(managedEntry, entryMethod);

		var request = Linker.DefineSymbol(FramebufferRequest, SectionKind.Data, 8, 144);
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
