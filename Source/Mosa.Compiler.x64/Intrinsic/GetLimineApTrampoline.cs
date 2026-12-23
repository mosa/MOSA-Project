// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.Framework;
using Mosa.Compiler.Framework.Linker;

namespace Mosa.Compiler.x64.Intrinsic;

internal static partial class IntrinsicMethods
{
	private const string LimineApTrampolineSymbol = "$X64LimineApTrampoline$";
	private const string LimineApTrampolineResource = "Mosa.Compiler.x64.LimineApTrampoline.bin";

	[IntrinsicMethod("Mosa.Compiler.x64.Intrinsic::GetLimineApTrampoline")]
	private static void GetLimineApTrampoline(Context context, Transform transform)
	{
		lock (transform.Linker)
		{
			var existing = transform.Linker.GetSymbol(LimineApTrampolineSymbol);
			if (existing.Size == 0)
			{
				using var stream = typeof(IntrinsicMethods).Assembly.GetManifestResourceStream(LimineApTrampolineResource)
					?? throw new InvalidOperationException("Missing x64 Limine AP trampoline resource.");
				using var buffer = new MemoryStream();
				stream.CopyTo(buffer);
				var data = buffer.ToArray();
				if (data.Length != 160 || data[0] != 0xFA || data[128] != 0xFA || data[129] != 0x48)
					throw new InvalidOperationException("Invalid x64 Limine AP trampoline image.");
				transform.Linker.DefineSymbol(LimineApTrampolineSymbol, SectionKind.Text, 4096, (uint)data.Length, data);
			}
		}

		context.SetInstruction(IR.Move64, context.Result, Operand.CreateLabel(LimineApTrampolineSymbol, false));
	}
}
