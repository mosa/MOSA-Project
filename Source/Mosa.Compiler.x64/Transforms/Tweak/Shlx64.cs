// Copyright (c) MOSA Project. Licensed under the New BSD License.

namespace Mosa.Compiler.x64.Transforms.Tweak;

public sealed class Shlx64 : BaseRegisterOperandTransform
{
	public static readonly Shlx64 Instance = new();
	private Shlx64() : base(X64.Shlx64, X64.Mov64, true) { }
}
