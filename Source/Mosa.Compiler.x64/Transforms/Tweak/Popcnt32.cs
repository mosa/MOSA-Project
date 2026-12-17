// Copyright (c) MOSA Project. Licensed under the New BSD License.

namespace Mosa.Compiler.x64.Transforms.Tweak;

public sealed class Popcnt32 : BaseRegisterOperandTransform
{
	public static readonly Popcnt32 Instance = new();

	private Popcnt32() : base(X64.Popcnt32, X64.Mov32, false)
	{
	}
}
