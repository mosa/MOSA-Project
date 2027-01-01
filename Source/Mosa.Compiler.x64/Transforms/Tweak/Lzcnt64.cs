// Copyright (c) MOSA Project. Licensed under the New BSD License.

namespace Mosa.Compiler.x64.Transforms.Tweak;

public sealed class Lzcnt64 : BaseRegisterOperandTransform
{
	public static readonly Lzcnt64 Instance = new();

	private Lzcnt64() : base(X64.Lzcnt64, X64.Mov64, false)
	{
	}
}
