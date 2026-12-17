// Copyright (c) MOSA Project. Licensed under the New BSD License.

namespace Mosa.Compiler.x64.Transforms.Tweak;

public sealed class Blsr64 : BaseRegisterOperandTransform
{
	public static readonly Blsr64 Instance = new();

	private Blsr64() : base(X64.Blsr64, X64.Mov64, false)
	{
	}
}
