// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.Common.Exceptions;
using Mosa.Compiler.Framework;
using Mosa.Compiler.RISCV64.Transforms;

namespace Mosa.Compiler.RISCV64.Transforms.BaseIR;

public sealed class FloatingPointMoveTransform : BaseRISCV64Transform
{
	public FloatingPointMoveTransform(BaseInstruction source) : base(source) { }

	public override void Transform(Context context, Transform transform)
	{
		var result = context.Result;
		var source = context.Operand1;
		if (source.IsFloatingPoint && (source.IsLabel || source.IsConstant && !source.IsOnStack))
		{
			MoveConstantToFloatRegister(context, transform, result, source);
			context.Empty();
			return;
		}

		if (result.IsFloatingPoint && source.IsFloatingPoint && (result.IsOnStack || source.IsOnStack))
		{
			MoveStackValue(context, transform, result, source);
			return;
		}

		if (result.IsFloatingPoint == source.IsFloatingPoint)
		{
			if (result.IsFloatingPoint && (result.IsVirtualRegister || source.IsVirtualRegister))
			{
				var integer = transform.VirtualRegisters.Allocate(source.IsR4 ? PrimitiveType.Int32 : PrimitiveType.Int64);
				var zeroRegister = transform.PhysicalRegisters.Allocate64(CPURegister.Zero);
				context.SetInstruction(source.IsR4 ? RISCV64.FmvXW : RISCV64.FmvXD, integer, source, zeroRegister);
				context.AppendInstruction(source.IsR4 ? RISCV64.FmvWX : RISCV64.FmvDX, result, integer, zeroRegister);
				return;
			}
			context.Empty();
			new Architecture().InsertMoveInstruction(context, result, source);
			return;
		}

		var zero = transform.PhysicalRegisters.Allocate64(CPURegister.Zero);
		if (result.IsFloatingPoint)
		{
			var integer = MoveConstantToRegister(transform, context, source);
			context.SetInstruction(source.IsR4 ? RISCV64.FmvWX : RISCV64.FmvDX, result, integer, zero);
			return;
		}

		if (!source.IsFloatingPoint)
			throw new CompilerException($"Invalid RISC-V floating-point move: {context}");
		context.SetInstruction(source.IsR4 ? RISCV64.FmvXW : RISCV64.FmvXD, result, source, zero);
	}

	private static void MoveStackValue(Context context, Transform transform, Operand result, Operand source)
	{
		var load = source.IsR4 ? RISCV64.Flw : RISCV64.Fld;
		var store = source.IsR4 ? RISCV64.Fsw : RISCV64.Fsd;
		if (source.IsOnStack && result.IsOnStack)
		{
			var temporary = transform.VirtualRegisters.Allocate(source);
			context.SetInstruction(load, temporary, transform.StackFrame, source);
			context.AppendInstruction(store, null, transform.StackFrame, result, temporary);
			return;
		}

		if (source.IsOnStack)
		{
			context.SetInstruction(load, result, transform.StackFrame, source);
			return;
		}

		context.SetInstruction(store, null, transform.StackFrame, result, source);
	}

	internal static void MoveConstantToFloatRegister(Context context, Transform transform, Operand result, Operand source)
	{
		var label = source.IsLabel ? source : transform.CreateFloatingPointLabel(source);
		var address = transform.VirtualRegisters.Allocate64();
		var bits = transform.VirtualRegisters.Allocate(source.IsR4 ? PrimitiveType.Int32 : PrimitiveType.Int64);
		var insertion = context.InsertBefore();
		insertion.SetInstruction(RISCV64.LoadAddress, address, label);
		insertion.AppendInstruction(source.IsR4 ? RISCV64.Lw : RISCV64.Ld, bits, address, Operand.Constant64_0);
		var zero = transform.PhysicalRegisters.Allocate64(CPURegister.Zero);
		insertion.AppendInstruction(source.IsR4 ? RISCV64.FmvWX : RISCV64.FmvDX, result, bits, zero);
	}
}

public sealed class FloatingPointBinaryTransform : BaseRISCV64Transform
{
	private readonly BaseInstruction instruction;

	public FloatingPointBinaryTransform(BaseInstruction source, BaseInstruction target) : base(source) => instruction = target;

	public override void Transform(Context context, Transform transform)
	{
		var left = MoveConstantToFloatRegister(context, transform, context.Operand1);
		var right = MoveConstantToFloatRegister(context, transform, context.Operand2);
		context.SetInstruction(instruction, context.Result, left, right);
	}

	internal static Operand MoveConstantToFloatRegister(Context context, Transform transform, Operand operand)
	{
		if (!operand.IsFloatingPoint || operand.IsOnStack || !operand.IsConstant && !operand.IsLabel)
			return operand;
		var result = transform.VirtualRegisters.Allocate(operand);
		FloatingPointMoveTransform.MoveConstantToFloatRegister(context, transform, result, operand);
		return result;
	}
}

public sealed class FloatingPointConvertTransform : BaseRISCV64Transform
{
	private readonly BaseInstruction instruction;
	private readonly bool sourceIsFloatingPoint;

	public FloatingPointConvertTransform(BaseInstruction source, BaseInstruction target, bool sourceIsFloatingPoint)
		: base(source)
	{
		instruction = target;
		this.sourceIsFloatingPoint = sourceIsFloatingPoint;
	}

	public override void Transform(Context context, Transform transform)
	{
		var operand = sourceIsFloatingPoint
			? FloatingPointBinaryTransform.MoveConstantToFloatRegister(context, transform, context.Operand1)
			: MoveConstantToRegister(transform, context, context.Operand1);
		context.SetInstruction(instruction, context.Result, operand);
	}
}

public sealed class FloatingPointCompareTransform : BaseRISCV64Transform
{
	private readonly BaseInstruction equal;
	private readonly BaseInstruction less;
	private readonly BaseInstruction lessOrEqual;

	public FloatingPointCompareTransform(BaseInstruction source, BaseInstruction equal, BaseInstruction less, BaseInstruction lessOrEqual)
		: base(source)
	{
		this.equal = equal;
		this.less = less;
		this.lessOrEqual = lessOrEqual;
	}

	public override void Transform(Context context, Transform transform)
	{
		var node = context.Node;
		var result = context.Result;
		var condition = context.ConditionCode;
		var leftOperand = context.Operand1;
		var rightOperand = context.Operand2;
		var left = FloatingPointBinaryTransform.MoveConstantToFloatRegister(context, transform, leftOperand);
		var right = FloatingPointBinaryTransform.MoveConstantToFloatRegister(context, transform, rightOperand);
		var first = transform.VirtualRegisters.Allocate32();
		var second = transform.VirtualRegisters.Allocate32();
		context = new Context(node);

		switch (condition)
		{
			case ConditionCode.Equal:
				context.SetInstruction(equal, result, left, right);
				return;
			case ConditionCode.NotEqual:
				context.SetInstruction(equal, result, left, right);
				context.AppendInstruction(RISCV64.Xori, result, result, Operand.Constant64_1);
				return;
			case ConditionCode.Less:
				context.SetInstruction(less, result, left, right);
				return;
			case ConditionCode.LessOrEqual:
				context.SetInstruction(lessOrEqual, result, left, right);
				return;
			case ConditionCode.Greater:
				context.SetInstruction(less, result, right, left);
				return;
			case ConditionCode.GreaterOrEqual:
				context.SetInstruction(lessOrEqual, result, right, left);
				return;
			case ConditionCode.UnsignedLess:
				// clt.un is ordered-less OR unordered.
				context.SetInstruction(less, first, left, right);
				context.AppendInstruction(equal, second, left, left);
				context.AppendInstruction(RISCV64.Xori, second, second, Operand.Constant64_1);
				context.AppendInstruction(equal, result, right, right);
				context.AppendInstruction(RISCV64.Xori, result, result, Operand.Constant64_1);
				context.AppendInstruction(RISCV64.Or, second, second, result);
				context.AppendInstruction(RISCV64.Or, result, first, second);
				return;
			case ConditionCode.UnsignedLessOrEqual:
				// ble.un is ordered-less-or-equal OR unordered.
				context.SetInstruction(lessOrEqual, first, left, right);
				context.AppendInstruction(equal, second, left, left);
				context.AppendInstruction(RISCV64.Xori, second, second, Operand.Constant64_1);
				context.AppendInstruction(equal, result, right, right);
				context.AppendInstruction(RISCV64.Xori, result, result, Operand.Constant64_1);
				context.AppendInstruction(RISCV64.Or, second, second, result);
				context.AppendInstruction(RISCV64.Or, result, first, second);
				return;
			case ConditionCode.UnsignedGreater:
				// cgt.un is ordered-greater OR unordered.
				context.SetInstruction(less, first, right, left);
				context.AppendInstruction(equal, second, left, left);
				context.AppendInstruction(RISCV64.Xori, second, second, Operand.Constant64_1);
				context.AppendInstruction(equal, result, right, right);
				context.AppendInstruction(RISCV64.Xori, result, result, Operand.Constant64_1);
				context.AppendInstruction(RISCV64.Or, second, second, result);
				context.AppendInstruction(RISCV64.Or, result, first, second);
				return;
			case ConditionCode.UnsignedGreaterOrEqual:
				// bge.un is ordered-greater-or-equal OR unordered.
				context.SetInstruction(lessOrEqual, first, right, left);
				context.AppendInstruction(equal, second, left, left);
				context.AppendInstruction(RISCV64.Xori, second, second, Operand.Constant64_1);
				context.AppendInstruction(equal, result, right, right);
				context.AppendInstruction(RISCV64.Xori, result, result, Operand.Constant64_1);
				context.AppendInstruction(RISCV64.Or, second, second, result);
				context.AppendInstruction(RISCV64.Or, result, first, second);
				return;
			default:
				throw new NotSupportedException($"Unsupported RISC-V floating-point condition {condition}");
		}
	}
}

public static class FloatingPointTransforms
{
	public static readonly List<BaseTransform> List = new()
	{
		new FloatingPointMoveTransform(IR.MoveR4),
		new FloatingPointMoveTransform(IR.MoveR8),
		new LoadTransform(IR.LoadR4, RISCV64.Flw),
		new LoadTransform(IR.LoadR8, RISCV64.Fld),
		new LoadParamTransform(IR.LoadParamR4, RISCV64.Flw),
		new LoadParamTransform(IR.LoadParamR8, RISCV64.Fld),
		new StoreTransform(IR.StoreR4, RISCV64.Fsw),
		new StoreTransform(IR.StoreR8, RISCV64.Fsd),
		new StoreParamTransform(IR.StoreParamR4, RISCV64.Fsw),
		new StoreParamTransform(IR.StoreParamR8, RISCV64.Fsd),
		new FloatingPointBinaryTransform(IR.AddR4, RISCV64.FaddS),
		new FloatingPointBinaryTransform(IR.AddR8, RISCV64.FaddD),
		new FloatingPointBinaryTransform(IR.SubR4, RISCV64.FsubS),
		new FloatingPointBinaryTransform(IR.SubR8, RISCV64.FsubD),
		new FloatingPointBinaryTransform(IR.MulR4, RISCV64.FmulS),
		new FloatingPointBinaryTransform(IR.MulR8, RISCV64.FmulD),
		new FloatingPointBinaryTransform(IR.DivR4, RISCV64.FdivS),
		new FloatingPointBinaryTransform(IR.DivR8, RISCV64.FdivD),
		new FloatingPointConvertTransform(IR.ConvertI32ToR4, RISCV64.FcvtSW, false),
		new FloatingPointConvertTransform(IR.ConvertI32ToR8, RISCV64.FcvtDW, false),
		new FloatingPointConvertTransform(IR.ConvertI64ToR4, RISCV64.FcvtSL, false),
		new FloatingPointConvertTransform(IR.ConvertI64ToR8, RISCV64.FcvtDL, false),
		new FloatingPointConvertTransform(IR.ConvertU32ToR4, RISCV64.FcvtSWu, false),
		new FloatingPointConvertTransform(IR.ConvertU32ToR8, RISCV64.FcvtDWu, false),
		new FloatingPointConvertTransform(IR.ConvertU64ToR4, RISCV64.FcvtSLu, false),
		new FloatingPointConvertTransform(IR.ConvertU64ToR8, RISCV64.FcvtDLu, false),
		new FloatingPointConvertTransform(IR.ConvertR4ToI32, RISCV64.FcvtWS, true),
		new FloatingPointConvertTransform(IR.ConvertR4ToU32, RISCV64.FcvtWUS, true),
		new FloatingPointConvertTransform(IR.ConvertR4ToI64, RISCV64.FcvtLS, true),
		new FloatingPointConvertTransform(IR.ConvertR4ToU64, RISCV64.FcvtLUS, true),
		new FloatingPointConvertTransform(IR.ConvertR8ToI32, RISCV64.FcvtWD, true),
		new FloatingPointConvertTransform(IR.ConvertR8ToU32, RISCV64.FcvtWUD, true),
		new FloatingPointConvertTransform(IR.ConvertR8ToI64, RISCV64.FcvtLD, true),
		new FloatingPointConvertTransform(IR.ConvertR8ToU64, RISCV64.FcvtLUD, true),
		new FloatingPointConvertTransform(IR.ConvertR4ToR8, RISCV64.FcvtDS, true),
		new FloatingPointConvertTransform(IR.ConvertR8ToR4, RISCV64.FcvtSD, true),
		new FloatingPointCompareTransform(IR.CompareR4, RISCV64.FeqS, RISCV64.FltS, RISCV64.FleS),
		new FloatingPointCompareTransform(IR.CompareR8, RISCV64.FeqD, RISCV64.FltD, RISCV64.FleD),
	};
}
