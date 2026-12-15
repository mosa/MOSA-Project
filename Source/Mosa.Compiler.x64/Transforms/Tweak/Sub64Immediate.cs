// Copyright (c) MOSA Project. Licensed under the New BSD License.

namespace Mosa.Compiler.x64.Transforms.Tweak;

public sealed class Sub64Immediate : BaseImmediate64
{
	public static readonly Sub64Immediate Instance = new();

	private Sub64Immediate() : base(X64.Sub64)
	{
	}
}
