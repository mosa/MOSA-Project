// Copyright (c) MOSA Project. Licensed under the New BSD License.

namespace Mosa.Compiler.x64.Transforms.Tweak;

public sealed class Popcnt64 : BaseRegisterOperandTransform
{
	public static readonly Popcnt64 Instance = new();

	private Popcnt64() : base(X64.Popcnt64, X64.Mov64, false)
	{
	}
}
