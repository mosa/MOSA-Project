// Copyright (c) MOSA Project. Licensed under the New BSD License.

namespace Mosa.Compiler.x64.Transforms.Tweak;

public sealed class Or64Immediate : BaseImmediate64
{
	public static readonly Or64Immediate Instance = new();

	private Or64Immediate() : base(X64.Or64)
	{
	}
}
