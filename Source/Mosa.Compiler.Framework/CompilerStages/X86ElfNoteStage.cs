// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.Framework.Linker.Elf;

namespace Mosa.Compiler.Framework.CompilerStages;

public sealed class X86ElfNoteStage : BaseCompilerStage
{
	protected override void Finalization()
	{
		KernelElfNotes.DefineX86Generation(Linker, MosaSettings.CpuGeneration);
	}
}
