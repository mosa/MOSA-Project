// Copyright (c) MOSA Project. Licensed under the New BSD License.

namespace Mosa.Compiler.x64.Transforms.Tweak;

public sealed class Sarx64 : BaseRegisterOperandTransform
{
	public static readonly Sarx64 Instance = new();
	private Sarx64() : base(X64.Sarx64, X64.Mov64, true) { }
}
