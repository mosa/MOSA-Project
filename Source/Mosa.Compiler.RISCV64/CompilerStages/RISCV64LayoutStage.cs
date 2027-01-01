// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.Common;
using Mosa.Compiler.Common.Exceptions;
using Mosa.Compiler.Framework;
using Mosa.Compiler.Framework.CompilerStages;
using Mosa.Compiler.Framework.Linker;
using Mosa.Runtime.RISCV64;

namespace Mosa.Compiler.RISCV64.CompilerStages;

/// <summary>
/// Validates the final RISC-V image layout and publishes its reserved boundary.
/// </summary>
public sealed class RISCV64LayoutStage : BaseCompilerStage
{
	protected override void Finalization()
	{
		if (TypeSystem.EntryPoint == null || string.IsNullOrEmpty(MosaSettings.OutputFile))
			return;

		if (MosaSettings.InitialStackLocation <= 0)
			throw new CompilerException("RISC-V initial stack must be positive.");
		var initialStack = (ulong)MosaSettings.InitialStackLocation;
		var reservedStackBytes = InitialLayout.BootStackSize;
		if ((initialStack & (Architecture.StackAlignment - 1)) != 0 || initialStack < reservedStackBytes)
			throw new CompilerException("RISC-V initial stack must be aligned and contain the terminal frame and initialization argument.");

		var stackBottom = initialStack - reservedStackBytes;
		ulong imageStart = ulong.MaxValue;
		ulong imageEnd = 0;
		foreach (var section in Linker.Sections)
		{
			if (section.Size == 0)
				continue;
			if (section.VirtualAddress > ulong.MaxValue - section.Size)
				throw new CompilerException($"RISC-V emitted {section.SectionKind} section exceeds the address space.");
			var sectionEnd = section.VirtualAddress + section.Size;
			if (section.VirtualAddress < imageStart)
				imageStart = section.VirtualAddress;
			if (sectionEnd > imageEnd)
				imageEnd = sectionEnd;
			if (stackBottom < sectionEnd && initialStack > section.VirtualAddress)
				throw new CompilerException($"RISC-V initial stack overlaps the emitted {section.SectionKind} section.");
		}

		var reservedEnd = Alignment.AlignUp(imageEnd, 0x1000);
		if (reservedEnd < imageEnd || reservedEnd >= stackBottom)
			throw new CompilerException("RISC-V image and initial stack leave no usable memory boundary.");
		if (imageStart == ulong.MaxValue)
			throw new CompilerException("RISC-V emitted image has no loadable sections.");
		var symbol = Linker.GetSymbol(InitialLayout.BootInfoSymbol);
		if (symbol.Size < 40)
			throw new CompilerException("RISC-V boot-info symbol is missing or too small.");
		var writer = new BinaryWriter(symbol.Stream);
		writer.SetPosition(16);
		writer.Write(reservedEnd);
		writer.Write(initialStack);
		writer.Write(imageStart);
	}
}
