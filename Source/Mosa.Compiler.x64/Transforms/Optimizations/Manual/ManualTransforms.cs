// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.Framework;

namespace Mosa.Compiler.x64.Transforms.Optimizations.Manual;

/// <summary>
/// Manual Optimizations Transformations
/// </summary>
public static class ManualTransforms
{
	public static readonly List<BaseTransform> List = new()
	{
		Rewrite.Add32ToInc32.Instance,  // TODO: x64
		Rewrite.Add32ToLea32.Instance,
		Rewrite.Add64ToLea64.Instance,
		Rewrite.And32Shr32ToBextr32.Instance,
		Rewrite.And64Shr64ToBextr64.Instance,
		Rewrite.Cmp32ToZero.Instance,   // TODO: x64
		Rewrite.Cmp32ToTest32.Instance, // TODO: x64
		Rewrite.Lea32ToInc32.Instance,
		Rewrite.Lea64ToInc64.Instance,
		Rewrite.Lea32ToDec32.Instance,
		Rewrite.Lea64ToDec64.Instance,
		Rewrite.Mov32ToXor32.Instance,
		Rewrite.Mov64ToXor64.Instance,
		Rewrite.Sub32ToDec32.Instance,  // TODO: x64
		Rewrite.Sub32ToLea32.Instance,
		Rewrite.Sub64ToLea64.Instance,
		Rewrite.Test32ToZero.Instance,

		Special.Deadcode.Instance,
		Special.Mov32ConstantReuse.Instance,

		Special.Mov32Coalescing.Instance,
		Special.Mov32Unless.Instance,
		Special.Mul32Ditto.Instance,
		//Special.Bt32Movzx8To32Setcc.Instance,

		//StrengthReduction.Mul32ByZero.Instance,
		//StrengthReduction.Mul32WithMov32ByZero.Instance,

		Stack.Add32.Instance,
		Stack.Add64.Instance,

		//Size.Add32By2ToInc32.Instance,
		//Size.Lea32By2.Instance,
	};
}
