// Copyright (c) MOSA Project. Licensed under the New BSD License.

namespace Mosa.Compiler.x64.Transforms.Tweak;

public sealed class And64Immediate : BaseImmediate64
{
	public static readonly And64Immediate Instance = new();

	private And64Immediate() : base(X64.And64)
	{
	}
}
