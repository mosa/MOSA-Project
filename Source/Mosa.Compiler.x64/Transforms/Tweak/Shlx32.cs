// Copyright (c) MOSA Project. Licensed under the New BSD License.

namespace Mosa.Compiler.x64.Transforms.Tweak;

public sealed class Shlx32 : BaseRegisterOperandTransform
{
	public static readonly Shlx32 Instance = new();
	private Shlx32() : base(X64.Shlx32, X64.Mov32, true) { }
}
