// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.Framework;

namespace Mosa.Compiler.x64.Transforms.Tweak;

/// <summary>
/// Tweak Transformation List
/// </summary>
public static class TweakTransforms
{
	public static readonly List<BaseTransform> List = new()
	{
		AndN32.Instance,
		AndN64.Instance,
		Blsr32.Instance,
		Blsr64.Instance,
		Lzcnt32.Instance,
		Lzcnt64.Instance,
		Popcnt32.Instance,
		Popcnt64.Instance,
		Sarx32.Instance,
		Sarx64.Instance,
		Shlx32.Instance,
		Shlx64.Instance,
		Shrx32.Instance,
		Shrx64.Instance,
		Tzcnt32.Instance,
		Tzcnt64.Instance,
		Cmp32.Instance,
		Cmp64.Instance,
		CMov32.Instance,
		CMov64.Instance,
		Mov32.Instance,
		Mov64.Instance,
		MovLoad16.Instance,
		MovLoad8.Instance,
		Movsd.Instance,
		Movss.Instance,
		MovStore16.Instance,
		MovStore64.Instance,
		MovStore8.Instance,
		Movzx16To32.Instance,
		Movzx16To64.Instance,
		Movzx8To32.Instance,
		Movzx8To64.Instance,
		Nop.Instance,
		Setcc.Instance,
		Add64Immediate.Instance,
		Adc64Immediate.Instance,
		Sub64Immediate.Instance,
		Sbb64Immediate.Instance,
		And64Immediate.Instance,
		Or64Immediate.Instance,
		Xor64Immediate.Instance,
		Cmp64Immediate.Instance,
		Test64Immediate.Instance,
	};
}
