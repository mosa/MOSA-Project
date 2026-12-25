// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.Framework;

namespace Mosa.Compiler.ARM64.Transforms.BaseIR;

public abstract class FloatingPointCompare : BaseIRTransform
{
	private readonly BaseInstruction instruction;

	protected FloatingPointCompare(BaseInstruction ir, BaseInstruction instruction) : base(ir, TransformType.Manual | TransformType.Transform)
	{
		this.instruction = instruction;
	}

	public override void Transform(Context context, Transform transform)
	{
		var result = context.Result;
		var condition = context.ConditionCode switch
		{
			ConditionCode.Less => ConditionCode.Signed,
			ConditionCode.LessOrEqual => ConditionCode.UnsignedLessOrEqual,
			ConditionCode.UnsignedLess => ConditionCode.Less,
			ConditionCode.UnsignedLessOrEqual => ConditionCode.LessOrEqual,
			_ => context.ConditionCode
		};
		var left = MoveConstantToFloatRegister(transform, context, context.Operand1);
		var right = MoveConstantToFloatRegister(transform, context, context.Operand2);

		context.SetInstruction(instruction, null, left, right);
		context.AppendInstruction(ARM64.CSet32, condition, result);
	}
}

public sealed class CompareR4 : FloatingPointCompare
{
	public static readonly CompareR4 Instance = new();
	private CompareR4() : base(IR.CompareR4, ARM64.FCmp32) { }
}

public sealed class CompareR8 : FloatingPointCompare
{
	public static readonly CompareR8 Instance = new();
	private CompareR8() : base(IR.CompareR8, ARM64.FCmp64) { }
}
