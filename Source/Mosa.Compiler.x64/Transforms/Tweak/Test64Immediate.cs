// Copyright (c) MOSA Project. Licensed under the New BSD License.

namespace Mosa.Compiler.x64.Transforms.Tweak;

public sealed class Test64Immediate : BaseImmediate64
{
	public static readonly Test64Immediate Instance = new();

	private Test64Immediate() : base(X64.Test64)
	{
	}
}
