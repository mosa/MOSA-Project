// Copyright (c) MOSA Project. Licensed under the New BSD License.

namespace Mosa.Compiler.x64.Transforms.Tweak;

public sealed class Sbb64Immediate : BaseImmediate64
{
	public static readonly Sbb64Immediate Instance = new();

	private Sbb64Immediate() : base(X64.Sbb64)
	{
	}
}
