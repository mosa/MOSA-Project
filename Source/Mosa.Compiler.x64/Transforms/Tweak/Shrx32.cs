// Copyright (c) MOSA Project. Licensed under the New BSD License.

namespace Mosa.Compiler.x64.Transforms.Tweak;

public sealed class Shrx32 : BaseRegisterOperandTransform
{
	public static readonly Shrx32 Instance = new();
	private Shrx32() : base(X64.Shrx32, X64.Mov32, true) { }
}
