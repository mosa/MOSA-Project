// Copyright (c) MOSA Project. Licensed under the New BSD License.

namespace Mosa.Compiler.x64.Transforms.Tweak;

public sealed class Cmp64Immediate : BaseImmediate64
{
	public static readonly Cmp64Immediate Instance = new();

	private Cmp64Immediate() : base(X64.Cmp64)
	{
	}
}
