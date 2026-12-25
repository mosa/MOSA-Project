// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.Framework;

namespace Mosa.Compiler.x86.Transforms.Optimizations.Manual.Rewrite;

public sealed class And32Shr32ToBextr32 : BaseTransform
{
	public static readonly And32Shr32ToBextr32 Instance = new();

	public override CpuFeature RequiredFeatures => CpuFeature.Bmi1;

	private And32Shr32ToBextr32() : base(X86.And32, TransformType.Manual | TransformType.Optimization)
	{
	}

	public override bool Match(Context context, Transform transform)
	{
		return !transform.AreCPURegistersAllocated
			&& TryMatchBitFieldExtraction(context, X86.Shr32, X86.Shrx32, true, out var value, out var count, out _)
			&& value.IsVirtualRegister
			&& (count.IsResolvedConstant || count.IsVirtualRegister)
			&& !AreAnyStatusFlagsUsed(context, transform.Window);
	}

	public override void Transform(Context context, Transform transform)
	{
		TryMatchBitFieldExtraction(context, X86.Shr32, X86.Shrx32, true, out var value, out var count, out var bitLength);
		var result = context.Result;
		var length = (uint)bitLength << 8;
		var control = transform.VirtualRegisters.Allocate32();

		if (count.IsResolvedConstant)
		{
			var controlValue = length | (count.ConstantUnsigned32 & 31);
			context.SetInstruction(X86.Mov32, control, Operand.CreateConstant32(controlValue));
		}
		else
		{
			var start = transform.VirtualRegisters.Allocate32();
			context.SetInstruction(X86.And32, start, count, Operand.CreateConstant32(31));
			context.AppendInstruction(X86.Or32, control, start, Operand.CreateConstant32(length));
		}

		context.AppendInstruction(X86.Bextr32, result, value, control);
	}
}
