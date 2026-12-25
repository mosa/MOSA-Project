// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.Common.Exceptions;
using Mosa.Compiler.Framework;

namespace Mosa.Compiler.ARM64.Transforms.BaseIR;

public abstract class BaseIRTransform : BaseARM64Transform
{
	protected BaseIRTransform(BaseInstruction instruction, TransformType type, bool log = false)
		: base(instruction, type, log)
	{
	}

	public override bool Match(Context context, Transform transform) => true;

	protected static void TransformShift(Context context, Transform transform, BaseInstruction instruction32, BaseInstruction instruction64, bool unsigned)
	{
		var is64Bit = context.Result.IsInt64;
		if (!is64Bit && !context.Result.IsInt32)
			throw new CompilerException($"ARM64 shift requires an integer result: {context}");

		var value = MaterializeShiftValue(transform, context, context.Operand1, is64Bit, unsigned);
		var count = MaterializeShiftCount(transform, context, context.Operand2, is64Bit);
		context.SetInstruction(is64Bit ? instruction64 : instruction32, context.Result, value, count);
	}

	protected static void TransformMultiply(Context context, Transform transform, bool is64Bit, bool unsigned)
	{
		Framework.Transform.MoveConstantRight(context);
		var operand1 = MaterializeMultiplyOperand(transform, context, context.Operand1, is64Bit, unsigned);
		var operand2 = MaterializeMultiplyOperand(transform, context, context.Operand2, is64Bit, unsigned);
		context.SetInstruction(is64Bit ? ARM64.Mul64 : ARM64.Mul32, context.Result, operand1, operand2);
	}

	private static Operand MaterializeShiftValue(Transform transform, Context context, Operand operand, bool is64Bit, bool unsigned)
	{
		operand = BaseARM64Transform.MoveConstantToRegister(transform, context, operand);
		if (is64Bit == operand.IsInt64)
			return operand;

		var converted = is64Bit ? transform.VirtualRegisters.Allocate64() : transform.VirtualRegisters.Allocate32();
		var instruction = is64Bit
			? unsigned ? ARM64.Mov32 : ARM64.Sxtw64
			: ARM64.Mov32;
		context.InsertBefore().SetInstruction(instruction, converted, operand);
		return converted;
	}

	private static Operand MaterializeShiftCount(Transform transform, Context context, Operand operand, bool is64Bit)
	{
		var maximum = is64Bit ? 63 : 31;
		if (operand.IsResolvedConstant)
		{
			var value = operand.IsInt32 ? operand.ConstantSigned32 : operand.ConstantSigned64;
			if (value < 0 || value > maximum)
				throw new CompilerException($"ARM64 shift immediate is out of range: {context}");
			return Operand.CreateConstant32((uint)value);
		}

		operand = BaseARM64Transform.MoveConstantToRegister(transform, context, operand);
		if (operand.IsInt32)
			return operand;

		var count = transform.VirtualRegisters.Allocate32();
		context.InsertBefore().SetInstruction(ARM64.Mov32, count, operand);
		return count;
	}

	protected static Operand MaterializeMultiplyOperand(Transform transform, Context context, Operand operand, bool is64Bit, bool unsigned)
	{
		operand = BaseARM64Transform.MoveConstantToRegister(transform, context, operand);
		if (!is64Bit || !operand.IsInt32)
			return operand;

		var extended = transform.VirtualRegisters.Allocate64();
		context.InsertBefore().SetInstruction(unsigned ? ARM64.Mov32 : ARM64.Sxtw64, extended, operand);
		return extended;
	}
}
