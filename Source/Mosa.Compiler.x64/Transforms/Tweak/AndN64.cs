// Copyright (c) MOSA Project. Licensed under the New BSD License.

namespace Mosa.Compiler.x64.Transforms.Tweak;

public sealed class AndN64 : BaseRegisterOperandTransform
{
	public static readonly AndN64 Instance = new();
	private AndN64() : base(X64.AndN64, X64.Mov64, true) { }
}
