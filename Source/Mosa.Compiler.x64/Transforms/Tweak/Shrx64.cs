// Copyright (c) MOSA Project. Licensed under the New BSD License.

namespace Mosa.Compiler.x64.Transforms.Tweak;

public sealed class Shrx64 : BaseRegisterOperandTransform
{
	public static readonly Shrx64 Instance = new();
	private Shrx64() : base(X64.Shrx64, X64.Mov64, true) { }
}
