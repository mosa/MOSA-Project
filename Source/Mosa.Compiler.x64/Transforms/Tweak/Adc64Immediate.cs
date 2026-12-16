// Copyright (c) MOSA Project. Licensed under the New BSD License.

namespace Mosa.Compiler.x64.Transforms.Tweak;

public sealed class Adc64Immediate : BaseImmediate64
{
	public static readonly Adc64Immediate Instance = new();

	private Adc64Immediate() : base(X64.Adc64)
	{
	}
}
