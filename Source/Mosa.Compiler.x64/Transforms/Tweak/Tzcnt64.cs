// Copyright (c) MOSA Project. Licensed under the New BSD License.

namespace Mosa.Compiler.x64.Transforms.Tweak;

public sealed class Tzcnt64 : BaseRegisterOperandTransform
{
	public static readonly Tzcnt64 Instance = new();

	private Tzcnt64() : base(X64.Tzcnt64, X64.Mov64, false)
	{
	}
}
