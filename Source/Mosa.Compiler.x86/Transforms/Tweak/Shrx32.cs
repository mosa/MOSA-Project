// Copyright (c) MOSA Project. Licensed under the New BSD License.

namespace Mosa.Compiler.x86.Transforms.Tweak;

public sealed class Shrx32 : BaseRegisterOperandTransform
{
	public static readonly Shrx32 Instance = new();
	private Shrx32() : base(X86.Shrx32, X86.Mov32, true) { }
}
