// Copyright (c) MOSA Project. Licensed under the New BSD License.

namespace Mosa.Compiler.x86.Transforms.Tweak;

public sealed class Sarx32 : BaseRegisterOperandTransform
{
	public static readonly Sarx32 Instance = new();
	private Sarx32() : base(X86.Sarx32, X86.Mov32, true) { }
}
