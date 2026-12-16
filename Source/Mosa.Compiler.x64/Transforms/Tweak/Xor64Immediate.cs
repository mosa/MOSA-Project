// Copyright (c) MOSA Project. Licensed under the New BSD License.

namespace Mosa.Compiler.x64.Transforms.Tweak;

public sealed class Xor64Immediate : BaseImmediate64
{
	public static readonly Xor64Immediate Instance = new();

	private Xor64Immediate() : base(X64.Xor64)
	{
	}
}
