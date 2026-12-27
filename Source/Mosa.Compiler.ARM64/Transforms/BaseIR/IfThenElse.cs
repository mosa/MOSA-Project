// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.Framework;

namespace Mosa.Compiler.ARM64.Transforms.BaseIR;

public abstract class IfThenElse : BaseIRTransform
{
	private readonly BaseInstruction compare;
	private readonly BaseInstruction select;

	private protected IfThenElse(BaseInstruction ir, BaseInstruction compare, BaseInstruction select)
		: base(ir, TransformType.Manual | TransformType.Transform)
	{
		this.compare = compare;
		this.select = select;
	}

	public override void Transform(Context context, Transform transform)
	{
		var result = context.Result;
		var condition = MoveConstantToRegister(transform, context, context.Operand1);
		var trueValue = MoveConstantToRegister(transform, context, context.Operand2);
		var falseValue = MoveConstantToRegister(transform, context, context.Operand3);

		context.SetInstruction(compare, null, condition, Operand.Constant32_0);
		context.AppendInstruction(select, ConditionCode.NotEqual, result, trueValue, falseValue);
	}
}

public sealed class IfThenElse32 : IfThenElse
{
	public static readonly IfThenElse32 Instance = new();
	private IfThenElse32() : base(IR.IfThenElse32, ARM64.Cmp32, ARM64.CSel32) { }
}

public sealed class IfThenElse64 : IfThenElse
{
	public static readonly IfThenElse64 Instance = new();
	private IfThenElse64() : base(IR.IfThenElse64, ARM64.Cmp64, ARM64.CSel64) { }
}

public sealed class IfThenElseObject : IfThenElse
{
	public static readonly IfThenElseObject Instance = new();
	private IfThenElseObject() : base(IR.IfThenElseObject, ARM64.Cmp64, ARM64.CSel64) { }
}

public sealed class IfThenElseManagedPointer : IfThenElse
{
	public static readonly IfThenElseManagedPointer Instance = new();
	private IfThenElseManagedPointer() : base(IR.IfThenElseManagedPointer, ARM64.Cmp64, ARM64.CSel64) { }
}
