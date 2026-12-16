// Copyright (c) MOSA Project. Licensed under the New BSD License.

namespace Mosa.Compiler.x64.Transforms.Tweak;

public sealed class Blsr32 : BaseRegisterOperandTransform
{
	public static readonly Blsr32 Instance = new();

	private Blsr32() : base(X64.Blsr32, X64.Mov32, false)
	{
	}
}
