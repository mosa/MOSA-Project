// Copyright (c) MOSA Project. Licensed under the New BSD License.

namespace Mosa.Compiler.x64.Transforms.Tweak;

public sealed class Tzcnt32 : BaseRegisterOperandTransform
{
	public static readonly Tzcnt32 Instance = new();

	private Tzcnt32() : base(X64.Tzcnt32, X64.Mov32, false)
	{
	}
}
