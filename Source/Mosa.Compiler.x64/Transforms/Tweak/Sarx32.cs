// Copyright (c) MOSA Project. Licensed under the New BSD License.

namespace Mosa.Compiler.x64.Transforms.Tweak;

public sealed class Sarx32 : BaseRegisterOperandTransform
{
	public static readonly Sarx32 Instance = new();
	private Sarx32() : base(X64.Sarx32, X64.Mov32, true) { }
}
