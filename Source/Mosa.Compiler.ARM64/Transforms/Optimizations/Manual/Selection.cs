// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.Framework;

namespace Mosa.Compiler.ARM64.Transforms.Optimizations.Manual;

public abstract class AndNotSelection : BaseTransform
{
	private readonly BaseInstruction not;
	private readonly BaseInstruction bic;

	private protected AndNotSelection(BaseInstruction and, BaseInstruction not, BaseInstruction bic)
		: base(and, TransformType.Manual | TransformType.Optimization)
	{
		this.not = not;
		this.bic = bic;
	}

	public override bool Match(Context context, Transform transform)
	{
		if (transform.AreCPURegistersAllocated || context.Node.IsSetFlags)
			return false;

		return TryGetNot(context, context.Operand1, context.Operand2, out _) ||
			TryGetNot(context, context.Operand2, context.Operand1, out _);
	}

	public override void Transform(Context context, Transform transform)
	{
		if (!TryGetNot(context, context.Operand1, context.Operand2, out var definition))
			TryGetNot(context, context.Operand2, context.Operand1, out definition);

		var result = context.Result;
		var inverted = definition.Result;
		var source = context.Operand1 == inverted ? context.Operand2 : context.Operand1;
		var operand = definition.Operand1;
		var removeDefinition = inverted.Uses.Count == 1;
		context.SetInstruction(bic, result, source, operand);

		if (removeDefinition)
			definition.SetNop();
	}

	private bool TryGetNot(Context context, Operand candidate, Operand source, out Node definition)
	{
		definition = null;
		if (!candidate.IsVirtualRegister || !candidate.IsDefinedOnce)
			return false;

		var node = candidate.Definitions[0];
		if (node.Instruction != not || !IsLegalFirstOperand(source) || !IsLegalSecondOperand(node.Operand1))
			return false;

		if (context.Result.Primitive != candidate.Primitive || candidate.Primitive != source.Primitive)
			return false;

		if ((node.Operand1.IsVirtualRegister || node.Operand1.IsPhysicalRegister) && candidate.Primitive != node.Operand1.Primitive)
			return false;

		if (IsStackPointer(source) || IsStackPointer(node.Operand1) || IsStackPointer(context.Result))
			return false;

		if (context.Result == candidate || context.Result == source || context.Result == node.Operand1)
			return false;

		definition = node;
		return true;
	}

	private static bool IsStackPointer(Operand operand)
	{
		return operand != null && operand.IsPhysicalRegister && operand.Register == CPURegister.SP;
	}

	private static bool IsLegalFirstOperand(Operand operand)
	{
		return operand.IsVirtualRegister || operand.IsPhysicalRegister;
	}

	private bool IsLegalSecondOperand(Operand operand)
	{
		if (operand.IsVirtualRegister || operand.IsPhysicalRegister)
			return true;

		if (!operand.IsResolvedConstant)
			return false;

		return bic == ARM64.Bic32
			? OpcodeEncoder.IsLogicalImmediateNot32((uint)operand.ConstantUnsigned64)
			: OpcodeEncoder.IsLogicalImmediateNot64(operand.ConstantUnsigned64);
	}
}

public sealed class And32Not32Selection : AndNotSelection
{
	public static readonly And32Not32Selection Instance = new();
	private And32Not32Selection() : base(ARM64.And32, ARM64.Mvn32, ARM64.Bic32) { }
}

public sealed class And64Not64Selection : AndNotSelection
{
	public static readonly And64Not64Selection Instance = new();
	private And64Not64Selection() : base(ARM64.And64, ARM64.Mvn64, ARM64.Bic64) { }
}
