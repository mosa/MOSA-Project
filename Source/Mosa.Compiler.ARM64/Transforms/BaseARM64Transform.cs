// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Diagnostics;
using Mosa.Compiler.Common.Exceptions;
using Mosa.Compiler.Framework;

namespace Mosa.Compiler.ARM64.Transforms
{
	public abstract class BaseARM64Transform : BaseTransform
	{
		public BaseARM64Transform(BaseInstruction instruction, TransformType type, bool log = false)
			: base(instruction, type, log)
		{ }

		#region Helpers

		public static void ExpandMul(Transform transform, Context context)
		{
			transform.SplitOperand(context.Result, out var resultLow, out var resultHigh);
			transform.SplitOperand(context.Operand1, out var op1L, out var op1H);
			transform.SplitOperand(context.Operand2, out var op2L, out var op2H);

			var v1 = transform.VirtualRegisters.Allocate32();
			var v2 = transform.VirtualRegisters.Allocate32();

			op1L = MoveConstantToRegister(transform, context, op1L);
			op1H = MoveConstantToRegister(transform, context, op1H);
			op2L = MoveConstantToRegister(transform, context, op2L);
			op2H = MoveConstantToRegister(transform, context, op2H);

			//umull		low, v1 <= op1l, op2l
			//mla		v2, <= op1l, op2h, v1
			//mla		high, <= op1h, op2l, v2

			//context.SetInstruction2(ARM64.UMull, v1, resultLow, op1L, op2L); // TODO
			//context.AppendInstruction(ARM64.Mla, v2, op1L, op2H, v1); // TODO
			//context.AppendInstruction(ARM64.Mla, resultHigh, op1H, op2L, v2); // TODO
		}

		public static void MoveConstantRightForComparison(Context context)
		{
			var operand1 = context.Operand1;
			var operand2 = context.Operand2;

			if (operand2.IsConstant || operand1.IsVirtualRegister)
				return;

			// Move constant to the right
			context.Operand1 = operand2;
			context.Operand2 = operand1;
			context.ConditionCode = context.ConditionCode.GetReverse();
		}

		public static void Translate(Transform transform, Context context, BaseInstruction instruction, bool allowImmediate)
		{
			var result = context.Result;
			var operand1 = context.Operand1;
			var options = context.Options;

			if (context.OperandCount == 1)
			{
				operand1 = operand1.IsFloatingPoint
					? MoveConstantToFloatRegisterOrImmediate(transform, context, operand1, allowImmediate)
					: MoveConstantToRegisterOrImmediate(transform, context, operand1, allowImmediate);

				context.SetInstruction(instruction, options, result, operand1);
			}
			else if (context.OperandCount == 2)
			{
				var operand2 = context.Operand2;

				operand1 = operand1.IsFloatingPoint
					? MoveConstantToFloatRegister(transform, context, operand1)
					: MoveConstantToRegister(transform, context, operand1);

				operand2 = operand2.IsFloatingPoint
					? MoveConstantToFloatRegisterOrImmediate(transform, context, operand2, allowImmediate)
					: MoveConstantToRegisterOrImmediate(transform, context, operand2, allowImmediate);

				// Shifted-register and extended-register arithmetic interpret Rm=31 as ZR, not SP.
				if ((instruction == ARM64.Add64 || instruction == ARM64.Sub64) && operand2.IsPhysicalRegister && operand2.Register == CPURegister.SP)
				{
					var copy = transform.VirtualRegisters.Allocate64();
					context.InsertBefore().SetInstruction(ARM64.Add64, copy, operand2, Operand.Constant64_0);
					operand2 = copy;
				}

				// Shifted-register arithmetic interprets register 31 as ZR, not SP.
				if (!operand2.IsConstant
					&& (result.IsPhysicalRegister && result.Register == CPURegister.SP || operand1.IsPhysicalRegister && operand1.Register == CPURegister.SP)
					&& (instruction == ARM64.Add64 || instruction == ARM64.Sub64))
				{
					instruction = instruction == ARM64.Add64 ? ARM64.AddExtended64 : ARM64.SubExtended64;
				}

				context.SetInstruction(instruction, options, result, operand1, operand2);
			}
		}

		public static void MoveConstantRight(Transform transform, Context context)
		{
			Debug.Assert(context.OperandCount == 2);
			Debug.Assert(context.Instruction.IsCommutative);

			var operand1 = context.Operand1;

			if (operand1.IsConstant && context.Instruction.IsCommutative)
			{
				var operand2 = context.Operand2;

				context.Operand1 = operand2;
				context.Operand2 = operand1;
			}
		}

		public static void TransformLoad(Transform transform, Context context, BaseInstruction loadInstruction, Operand result, Operand baseOperand, Operand offsetOperand)
		{
			var stackSlot = offsetOperand.IsOnStack ? offsetOperand : null;
			baseOperand = MoveConstantToRegister(transform, context, baseOperand);
			offsetOperand = MaterializeAddressOffset(transform, context, offsetOperand, loadInstruction);
			context.SetInstruction(loadInstruction, result, baseOperand, offsetOperand);
			if (!ReferenceEquals(stackSlot, offsetOperand))
				context.Node.RetainStackSlot(stackSlot);
		}

		public static void TransformStore(Transform transform, Context context, BaseInstruction storeInstruction, Operand baseOperand, Operand offsetOperand, Operand sourceOperand)
		{
			var stackSlot = offsetOperand.IsOnStack ? offsetOperand : null;
			baseOperand = MoveConstantToRegister(transform, context, baseOperand);
			sourceOperand = sourceOperand.IsFloatingPoint
				? MoveConstantToFloatRegister(transform, context, sourceOperand)
				: MoveConstantToRegister(transform, context, sourceOperand);
			offsetOperand = MaterializeAddressOffset(transform, context, offsetOperand, storeInstruction);
			context.SetInstruction(storeInstruction, null, baseOperand, offsetOperand, sourceOperand);
			if (!ReferenceEquals(stackSlot, offsetOperand))
				context.Node.RetainStackSlot(stackSlot);
		}

		private static Operand MaterializeAddressOffset(Transform transform, Context context, Operand offset, BaseInstruction instruction)
		{
			if (offset.IsLocalStack && !offset.IsResolvedConstant)
				return MoveStackOffsetToRegister(transform, context, offset);

			if (offset.IsResolvedConstant)
			{
				var signed = offset.IsInt32 ? offset.ConstantSigned32 : offset.ConstantSigned64;
				var scale = instruction == ARM64.Ldr8 || instruction == ARM64.Ldrsb32 || instruction == ARM64.Ldrsb64 || instruction == ARM64.Str8 ? 1
					: instruction == ARM64.Ldr16 || instruction == ARM64.Ldrsh32 || instruction == ARM64.Ldrsh64 || instruction == ARM64.Str16 ? 2
					: instruction == ARM64.Ldr32 || instruction == ARM64.Ldrsw64 || instruction == ARM64.Str32 || instruction == ARM64.FLdr32 || instruction == ARM64.FStr32 ? 4
					: instruction == ARM64.Ldr64 || instruction == ARM64.Str64 || instruction == ARM64.FLdr64 || instruction == ARM64.FStr64 ? 8 : 0;
				var normalized = Operand.CreateConstant64(unchecked((ulong)signed));
				if (scale != 0 && (signed >= -256 && signed <= 255 || signed >= 0 && signed % scale == 0 && signed / scale <= 4095))
					return offset.IsOnStack ? offset : normalized;
				return MoveConstantToRegister(transform, context, normalized);
			}

			if (offset.IsInt32 && (offset.IsVirtualRegister || offset.IsPhysicalRegister))
			{
				var extended = transform.VirtualRegisters.Allocate64();
				context.InsertBefore().SetInstruction(ARM64.Sxtw64, extended, offset);
				return extended;
			}

			return MoveConstantToRegister(transform, context, offset);
		}

		public static Operand MoveConstantToRegister(Transform transform, Context context, Operand operand)
		{
			return MoveConstantToRegisterOrImmediate(transform, context, operand, false);
		}

		public static Operand MoveStackOffsetToRegister(Transform transform, Context context, Operand operand)
		{
			if (operand.IsVirtualRegister || operand.IsPhysicalRegister)
				return operand;
			if (!operand.IsOnStack)
				throw new CompilerException($"ARM64 stack address requires a stack operand: {context}");
			if (transform.AreCPURegistersAllocated)
				throw new CompilerException($"Cannot allocate a stack-address temporary after register allocation: {context}");

			var value = transform.VirtualRegisters.Allocate64();
			var before = context.InsertBefore();
			var resolved = operand.IsResolvedConstant;
			var bits = resolved ? operand.ConstantUnsigned64 : 0;
			before.SetInstruction(ARM64.Movw64, value, resolved ? Operand.CreateConstant32((uint)(bits & 0xFFFF)) : operand);
			before.AppendInstruction(ARM64.Movt64, value, value, resolved ? Operand.CreateConstant32((uint)((bits >> 16) & 0xFFFF)) : operand);
			before.AppendInstruction(ARM64.Movt64Lsl32, value, value, resolved ? Operand.CreateConstant32((uint)((bits >> 32) & 0xFFFF)) : operand);
			before.AppendInstruction(ARM64.Movt64Lsl48, value, value, resolved ? Operand.CreateConstant32((uint)(bits >> 48)) : operand);
			return value;
		}

		public static Operand MoveConstantToRegisterOrImmediate(Transform transform, Context context, Operand operand)
		{
			return MoveConstantToRegisterOrImmediate(transform, context, operand, true);
		}

		public static Operand MoveConstantToRegisterOrImmediate(Transform transform, Context context, Operand operand, bool allowImmediate)
		{
			if (operand.IsVirtualRegister || operand.IsPhysicalRegister)
				return operand;

			if (!operand.IsConstant || operand.IsFloatingPoint || operand.IsValueType ||
				(operand.IsUnresolvedConstant && !operand.IsLabel && !operand.IsStaticField && !operand.IsLocalStack))
				throw new CompilerException($"Cannot materialize operand {operand} at {context}");

			if (transform.AreCPURegistersAllocated && !operand.IsPhysicalRegister)
				throw new CompilerException($"Cannot allocate a temporary for {operand} after register allocation");

			// Immediate legality depends on the consuming instruction, so this generic helper uses a register.
			var is32 = operand.IsInt32;
			var value = transform.VirtualRegisters.Allocate(operand);
			var before = context.InsertBefore();
			var resolved = operand.IsResolvedConstant;
			var bits = operand.ConstantUnsigned64;
			before.SetInstruction(is32 ? ARM64.Movw32 : ARM64.Movw64, value,
				resolved ? Operand.CreateConstant32((uint)(bits & 0xFFFF)) : operand);

			if (!resolved || ((bits >> 16) & 0xFFFF) != 0)
				before.AppendInstruction(is32 ? ARM64.Movt32 : ARM64.Movt64, value, value,
					resolved ? Operand.CreateConstant32((uint)((bits >> 16) & 0xFFFF)) : operand);

			if (!is32)
			{
				if (!resolved || ((bits >> 32) & 0xFFFF) != 0)
					before.AppendInstruction(ARM64.Movt64Lsl32, value, value,
						resolved ? Operand.CreateConstant32((uint)((bits >> 32) & 0xFFFF)) : operand);
				if (!resolved || ((bits >> 48) & 0xFFFF) != 0)
					before.AppendInstruction(ARM64.Movt64Lsl48, value, value,
						resolved ? Operand.CreateConstant32((uint)(bits >> 48)) : operand);
			}

			return value;
		}

		public static Operand MoveConstantToFloatRegisterOrImmediate(Transform transform, Context context, Operand operand)
		{
			return MoveConstantToFloatRegisterOrImmediate(transform, context, operand, true);
		}

		public static Operand MoveConstantToFloatRegister(Transform transform, Context context, Operand operand)
		{
			return MoveConstantToFloatRegisterOrImmediate(transform, context, operand, false);
		}

		public static Operand MoveConstantToFloatRegisterOrImmediate(Transform transform, Context context, Operand operand, bool allowImmediate)
		{
			if (operand.IsVirtualRegister || operand.IsPhysicalRegister)
				return operand;

			if (!operand.IsResolvedConstant || !operand.IsFloatingPoint)
				throw new CompilerException($"Cannot materialize floating-point operand {operand} at {context}");

			var result = transform.VirtualRegisters.Allocate(operand);
			var encodable = operand.IsR4
				? FloatImmediate.TryEncode(operand.ConstantFloat, out var singleImmediate)
				: FloatImmediate.TryEncode(operand.ConstantDouble, out singleImmediate);
			if (encodable)
			{
				context.InsertBefore().SetInstruction(operand.IsR4 ? ARM64.FMovImmediate32 : ARM64.FMovImmediate64, result, Operand.CreateConstant32(singleImmediate));
			}
			else
			{
				var bits = operand.IsR4
					? Operand.CreateConstant32(unchecked((uint)BitConverter.SingleToInt32Bits(operand.ConstantFloat)))
					: Operand.CreateConstant64(unchecked((ulong)BitConverter.DoubleToInt64Bits(operand.ConstantDouble)));
				var integer = MoveConstantToRegister(transform, context, bits);
				context.InsertBefore().SetInstruction(operand.IsR4 ? ARM64.FMovFromInt32 : ARM64.FMovFromInt64, result, integer);
			}

			return result;
		}

		public static Operand ConvertFloatToImm(Transform transform, Operand operand)
		{
			if (operand.IsPhysicalRegister || operand.IsVirtualRegister)
				return operand;

			if (operand.IsResolvedConstant && operand.IsR4 && FloatImmediate.TryEncode(operand.ConstantFloat, out var immediate32))
				return Operand.CreateConstant32(immediate32);
			if (operand.IsResolvedConstant && operand.IsR8 && FloatImmediate.TryEncode(operand.ConstantDouble, out var immediate64))
				return Operand.CreateConstant32(immediate64);

			throw new CompilerException($"Floating-point operand is not an ARM64 modified immediate: {operand}");
		}

		#endregion Helpers
	}
}
