// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.Common.Exceptions;
using Mosa.Compiler.Framework;

namespace Mosa.Compiler.RISCV64.Transforms;

public abstract class BaseRISCV64Transform : BaseTransform
{
	protected BaseRISCV64Transform(BaseInstruction instruction, TransformType type = TransformType.Manual | TransformType.Transform)
		: base(instruction, type)
	{
	}

	public override bool Match(Context context, Transform transform) => true;

	public static Operand MoveConstantToRegister(Transform transform, Context context, Operand operand)
	{
		if (operand.IsVirtualRegister || operand.IsPhysicalRegister)
			return operand;
		if (operand.IsUnresolvedConstant && (operand.IsLabel || operand.IsStaticField))
		{
			if (transform.AreCPURegistersAllocated)
				throw new CompilerException($"Cannot allocate an address temporary for {operand} after register allocation");
			var address = transform.VirtualRegisters.Allocate64();
			context.InsertBefore().SetInstruction(RISCV64.LoadAddress, address, operand);
			return address;
		}
		if (operand.IsFloatingPoint)
			throw new CompilerException($"Floating-point operand requires FloatingPointMoveTransform: {operand}");
		if (!operand.IsResolvedConstant)
			throw new CompilerException($"Cannot materialize operand {operand} at {context}");
		if (transform.AreCPURegistersAllocated)
			throw new CompilerException($"Cannot allocate a temporary for {operand} after register allocation");

		var result = transform.VirtualRegisters.Allocate(operand);
		new Architecture().InsertMoveInstruction(context.InsertBefore(), result, operand);
		return result;
	}

	public static Operand MoveConstantToRegisterOrImmediate(Transform transform, Context context, Operand operand)
	{
		if (operand.IsResolvedConstant && RISCV64Instruction.SignedConstant(operand) is >= -2048 and <= 2047)
			return operand;
		return MoveConstantToRegister(transform, context, operand);
	}

	public static void TransformLoad(Transform transform, Context context, BaseInstruction instruction)
	{
		transform.OrderLoadStoreOperands(context);
		var baseOperand = MoveConstantToRegister(transform, context, context.Operand1);
		var offset = context.Operand2.IsOnStack ? context.Operand2 : MoveConstantToRegisterOrImmediate(transform, context, context.Operand2);
		if (!offset.IsOnStack && !offset.IsResolvedConstant)
		{
			var address = transform.VirtualRegisters.Allocate64();
			context.InsertBefore().SetInstruction(RISCV64.Add, address, baseOperand, offset);
			baseOperand = address;
			offset = Operand.Constant64_0;
		}
		context.SetInstruction(instruction, context.Result, baseOperand, offset);
	}

	public static void TransformStore(Transform transform, Context context, BaseInstruction instruction)
	{
		var baseOperand = MoveConstantToRegister(transform, context, context.Operand1);
		var offset = context.Operand2.IsOnStack ? context.Operand2 : MoveConstantToRegisterOrImmediate(transform, context, context.Operand2);
		var valueOperand = context.Operand3;
		var value = valueOperand.IsFloatingPoint
			? Transforms.BaseIR.FloatingPointBinaryTransform.MoveConstantToFloatRegister(context, transform, valueOperand)
			: MoveConstantToRegister(transform, context, valueOperand);
		if (!offset.IsOnStack && !offset.IsResolvedConstant)
		{
			var address = transform.VirtualRegisters.Allocate64();
			context.InsertBefore().SetInstruction(RISCV64.Add, address, baseOperand, offset);
			baseOperand = address;
			offset = Operand.Constant64_0;
		}
		context.SetInstruction(instruction, null, baseOperand, offset, value);
	}

	public static void Compare(Transform transform, Context context, bool branch, bool is32Bit = false)
	{
		var condition = context.ConditionCode;
		var operand1 = MoveConstantToRegister(transform, context, context.Operand1);
		var operand2 = MoveConstantToRegister(transform, context, context.Operand2);
		var target = branch ? context.BranchTarget1 : null;
		if (is32Bit)
		{
			var unsigned = condition is ConditionCode.UnsignedGreater or ConditionCode.UnsignedGreaterOrEqual
				or ConditionCode.UnsignedLess or ConditionCode.UnsignedLessOrEqual;
			operand1 = Canonicalize32(transform, context, operand1, unsigned);
			operand2 = Canonicalize32(transform, context, operand2, unsigned);
		}

		switch (condition)
		{
			case ConditionCode.Equal:
			case ConditionCode.NotEqual:
				if (branch)
				{
					context.SetInstruction(condition == ConditionCode.Equal ? RISCV64.Beq : RISCV64.Bne, null, operand1, operand2, null);
					context.AddBranchTarget(target);
					return;
				}
				var zero = new PhysicalRegisters(false).Allocate64(CPURegister.Zero);
				context.SetInstruction(RISCV64.Xor, context.Result, operand1, operand2);
				context.AppendInstruction(RISCV64.Sltu, context.Result, zero, context.Result);
				if (condition == ConditionCode.Equal)
					context.AppendInstruction(RISCV64.Xori, context.Result, context.Result, Operand.CreateConstant64(1));
				return;
			case ConditionCode.Less:
			case ConditionCode.UnsignedLess:
				EmitSet(condition == ConditionCode.Less ? RISCV64.Slt : RISCV64.Sltu, transform, context, branch, operand1, operand2, target, false);
				return;
			case ConditionCode.GreaterOrEqual:
			case ConditionCode.UnsignedGreaterOrEqual:
				EmitSet(condition == ConditionCode.GreaterOrEqual ? RISCV64.Slt : RISCV64.Sltu, transform, context, branch, operand1, operand2, target, true);
				return;
			case ConditionCode.Greater:
			case ConditionCode.UnsignedGreater:
				EmitSet(condition == ConditionCode.Greater ? RISCV64.Slt : RISCV64.Sltu, transform, context, branch, operand2, operand1, target, false);
				return;
			case ConditionCode.LessOrEqual:
			case ConditionCode.UnsignedLessOrEqual:
				EmitSet(condition == ConditionCode.LessOrEqual ? RISCV64.Slt : RISCV64.Sltu, transform, context, branch, operand2, operand1, target, true);
				return;
			default:
				throw new NotSupportedException($"Unsupported RISC-V condition {condition}");
		}
	}

	private static Operand Canonicalize32(Transform transform, Context context, Operand operand, bool unsigned)
	{
		var result = transform.VirtualRegisters.Allocate64();
		var insertion = context.InsertBefore();
		insertion.SetInstruction(RISCV64.Slli, result, operand, Operand.CreateConstant64(32));
		insertion.AppendInstruction(unsigned ? RISCV64.Srli : RISCV64.Srai, result, result, Operand.CreateConstant64(32));
		return result;
	}

	private static void EmitSet(BaseInstruction instruction, Transform transform, Context context, bool branch,
		Operand left, Operand right, BasicBlock target, bool invert)
	{
		if (branch)
		{
			var branchInstruction = instruction == RISCV64.Slt
				? invert ? RISCV64.Bge : RISCV64.Blt
				: invert ? RISCV64.Bgeu : RISCV64.Bltu;
			context.SetInstruction(branchInstruction, null, left, right, null);
			context.AddBranchTarget(target);
			return;
		}

		context.SetInstruction(instruction, context.Result, left, right);
		if (invert)
			context.AppendInstruction(RISCV64.Xori, context.Result, context.Result, Operand.CreateConstant64(1));
	}
}
