// Copyright (c) MOSA Project. Licensed under the New BSD License.

namespace Mosa.Compiler.x86.Transforms.Tweak;

public sealed class AndN32 : BaseRegisterOperandTransform
{
	public static readonly AndN32 Instance = new();
	private AndN32() : base(X86.AndN32, X86.Mov32, true) { }
}
