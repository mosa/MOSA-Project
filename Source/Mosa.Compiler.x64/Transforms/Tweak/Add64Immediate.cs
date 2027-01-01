// Copyright (c) MOSA Project. Licensed under the New BSD License.

namespace Mosa.Compiler.x64.Transforms.Tweak;

public sealed class Add64Immediate : BaseImmediate64
{
	public static readonly Add64Immediate Instance = new();

	private Add64Immediate() : base(X64.Add64)
	{
	}
}
