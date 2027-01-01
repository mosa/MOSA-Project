// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.Framework;

namespace Mosa.Compiler.x64.Transforms.Optimizations.Manual.Rewrite;

public sealed class And32Shr32ToBextr32 : BaseTransform
{
	public static readonly And32Shr32ToBextr32 Instance = new();

	private And32Shr32ToBextr32() : base(X64.And32, TransformType.Manual | TransformType.Optimization)
	{
	}

	public override CpuFeature RequiredFeatures => CpuFeature.Bmi1;

	public override bool Match(Context context, Transform transform)
	{
		return !transform.AreCPURegistersAllocated
			&& TryMatchBitFieldExtraction(context, X64.Shr32, X64.Shrx32, true, out var value, out var count, out _)
			&& value.IsVirtualRegister
			&& (count.IsResolvedConstant || count.IsVirtualRegister)
			&& !AreAnyStatusFlagsUsed(context, transform.Window);
	}

	public override void Transform(Context context, Transform transform)
	{
		TryMatchBitFieldExtraction(context, X64.Shr32, X64.Shrx32, true, out var value, out var count, out var bitLength);
		var result = context.Result;
		var length = (uint)bitLength << 8;
		var control = transform.VirtualRegisters.Allocate32();

		if (count.IsResolvedConstant)
		{
			var controlValue = length | (count.ConstantUnsigned32 & 31);
			context.SetInstruction(X64.Mov32, control, Operand.CreateConstant32(controlValue));
		}
		else
		{
			var start = transform.VirtualRegisters.Allocate32();
			context.SetInstruction(X64.And32, start, count, Operand.CreateConstant32(31));
			context.AppendInstruction(X64.Or32, control, start, Operand.CreateConstant32(length));
		}

		context.AppendInstruction(X64.Bextr32, result, value, control);
	}
}
