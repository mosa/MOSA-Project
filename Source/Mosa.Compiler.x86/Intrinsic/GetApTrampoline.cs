// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.Framework;
using Mosa.Compiler.Framework.Linker;

namespace Mosa.Compiler.x86.Intrinsic;

internal static partial class IntrinsicMethods
{
	private const string ApTrampolineSymbol = "$X86ApTrampoline$";
	private const string ApTrampolineResource = "Mosa.Compiler.x86.ApTrampoline.bin";

	[IntrinsicMethod("Mosa.Compiler.x86.Intrinsic::GetApTrampoline")]
	private static void GetApTrampoline(Context context, Transform transform)
	{
		lock (transform.Linker)
		{
			var existing = transform.Linker.GetSymbol(ApTrampolineSymbol);
			if (existing.Size == 0)
			{
				using var stream = typeof(IntrinsicMethods).Assembly.GetManifestResourceStream(ApTrampolineResource)
					?? throw new InvalidOperationException("Missing x86 AP trampoline resource.");
				using var buffer = new MemoryStream();
				stream.CopyTo(buffer);
				var data = buffer.ToArray();
				if (data.Length != 512 || data[83] != 0xBE || data[84] != 0x34 || data[85] != 0x12 || data[86] != 0xCD || data[87] != 0xAB)
					throw new InvalidOperationException("Invalid x86 AP trampoline image or handoff patch location.");

				transform.Linker.DefineSymbol(ApTrampolineSymbol, SectionKind.ROData, 16, (uint)data.Length, data);
			}
		}

		context.SetInstruction(IR.Move32, context.Result, Operand.CreateLabel(ApTrampolineSymbol, true));
	}
}
