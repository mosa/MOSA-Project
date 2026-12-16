// Copyright (c) MOSA Project. Licensed under the New BSD License.

namespace Mosa.Compiler.x64.Transforms.Tweak;

public sealed class Lzcnt32 : BaseRegisterOperandTransform
{
	public static readonly Lzcnt32 Instance = new();

	private Lzcnt32() : base(X64.Lzcnt32, X64.Mov32, false)
	{
	}
}
