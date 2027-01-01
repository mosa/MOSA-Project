// Copyright (c) MOSA Project. Licensed under the New BSD License.

namespace Mosa.Compiler.x86.Transforms.Tweak;

public sealed class Shlx32 : BaseRegisterOperandTransform
{
	public static readonly Shlx32 Instance = new();
	private Shlx32() : base(X86.Shlx32, X86.Mov32, true) { }
}
