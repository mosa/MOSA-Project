// Copyright (c) MOSA Project. Licensed under the New BSD License.

namespace Mosa.Compiler.x64.Transforms.Tweak;

public sealed class AndN32 : BaseRegisterOperandTransform
{
	public static readonly AndN32 Instance = new();
	private AndN32() : base(X64.AndN32, X64.Mov32, true) { }
}
