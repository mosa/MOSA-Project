// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.Common.Exceptions;
using Mosa.Compiler.Framework;

namespace Mosa.Compiler.ARM64.Stages;

public sealed class StackOffsetFixupStage : BaseMethodCompilerStage
{
	protected override void Run()
	{
		if (HasPlatformInstructions)
			return;

		foreach (var block in BasicBlocks)
		{
			for (var node = block.First; !node.IsBlockEndInstruction; node = node.Next)
			{
				if (node.IsEmptyOrNop)
					continue;

				FixupConstantLanes(node);
				FixupMemoryOffset(node);
			}
		}
	}

	private static void FixupConstantLanes(Node node)
	{
		if (node.Instruction != ARM64.Movw32 && node.Instruction != ARM64.Movw64 &&
			node.Instruction != ARM64.Movt32 && node.Instruction != ARM64.Movt64 &&
			node.Instruction != ARM64.Movt64Lsl32 && node.Instruction != ARM64.Movt64Lsl48)
			return;

		for (var index = 0; index < node.OperandCount; index++)
		{
			var operand = node.GetOperand(index);
			if (operand == null || !operand.IsLocalStack || operand.IsVirtualRegister || operand.IsPhysicalRegister)
				continue;

			var shift = node.Instruction == ARM64.Movt32 || node.Instruction == ARM64.Movt64 ? 16
				: node.Instruction == ARM64.Movt64Lsl32 ? 32
				: node.Instruction == ARM64.Movt64Lsl48 ? 48 : 0;
			var value = (ulong)(operand.ConstantSigned64 >> shift) & 0xFFFF;
			node.SetOperand(index, Operand.CreateConstant32((uint)value));
		}
	}

	private void FixupMemoryOffset(Node node)
	{
		var load = node.Instruction == ARM64.Ldr8 || node.Instruction == ARM64.Ldr16 || node.Instruction == ARM64.Ldr32 || node.Instruction == ARM64.Ldr64 ||
			node.Instruction == ARM64.Ldrsb32 || node.Instruction == ARM64.Ldrsb64 || node.Instruction == ARM64.Ldrsh32 || node.Instruction == ARM64.Ldrsh64 || node.Instruction == ARM64.Ldrsw64 ||
			node.Instruction == ARM64.FLdr32 || node.Instruction == ARM64.FLdr64;
		var store = node.Instruction == ARM64.Str8 || node.Instruction == ARM64.Str16 || node.Instruction == ARM64.Str32 || node.Instruction == ARM64.Str64 ||
			node.Instruction == ARM64.FStr32 || node.Instruction == ARM64.FStr64;
		if (!load && !store)
			return;

		var offsetIndex = 1;
		if (offsetIndex >= node.OperandCount)
			throw new CompilerException($"Invalid ARM64 memory operand layout: {node}");

		var offset = node.GetOperand(offsetIndex);
		if (offset == null || !offset.IsOnStack)
			return;

		var signed = offset.ConstantSigned64;
		if (TryNormalizeImmediate(node, offsetIndex, signed))
			return;

		LegalizeLargeOffset(node, offsetIndex, signed);
	}

	private void LegalizeLargeOffset(Node node, int offsetIndex, long signed)
	{
		var baseOperand = node.Operand1;
		if (!baseOperand.IsPhysicalRegister || baseOperand.Register != MethodCompiler.Architecture.StackFrameRegister && baseOperand.Register != MethodCompiler.Architecture.StackPointerRegister)
			throw new CompilerException($"ARM64 large stack offset requires an FP or SP base: {node}");

		var stackSlot = node.GetOperand(offsetIndex);
		var scratchRegister = MethodCompiler.Architecture.IntegerScratchRegister;
		if (scratchRegister == null)
			throw new CompilerException($"ARM64 large stack offset requires a reserved scratch register: {node}");
		for (var index = 0; index < node.ResultCount; index++)
			EnsureScratchIsUnused(node.GetResult(index), scratchRegister, node);
		for (var index = 0; index < node.OperandCount; index++)
			EnsureScratchIsUnused(node.GetOperand(index), scratchRegister, node);

		var scratch = MethodCompiler.PhysicalRegisters.Allocate64(scratchRegister);
		var context = new Context(node).InsertBefore();
		var bits = unchecked((ulong)signed);
		context.SetInstruction(ARM64.Movw64, scratch, Operand.CreateConstant32((uint)(bits & 0xFFFF)));
		context = context.InsertAfter();
		context.SetInstruction(ARM64.Movt64, scratch, scratch, Operand.CreateConstant32((uint)((bits >> 16) & 0xFFFF)));
		context = context.InsertAfter();
		context.SetInstruction(ARM64.Movt64Lsl32, scratch, scratch, Operand.CreateConstant32((uint)((bits >> 32) & 0xFFFF)));
		context = context.InsertAfter();
		context.SetInstruction(ARM64.Movt64Lsl48, scratch, scratch, Operand.CreateConstant32((uint)(bits >> 48)));
		var address = context.InsertAfter();
		address.SetInstruction(ARM64.AddExtended64, scratch, baseOperand, scratch);
		address.Node.RetainStackSlot(stackSlot);
		node.RetainStackSlot(stackSlot);
		node.SetOperand(0, scratch);
		node.SetOperand(offsetIndex, Operand.Constant64_0);
	}

	private static void EnsureScratchIsUnused(Operand operand, PhysicalRegister scratchRegister, Node node)
	{
		if (operand != null && operand.IsPhysicalRegister && operand.Register == scratchRegister)
			throw new CompilerException($"ARM64 stack scratch register conflicts with memory operand: {node}");
	}

	private static bool TryNormalizeImmediate(Node node, int offsetIndex, long signed)
	{
		var scale = node.Instruction == ARM64.Ldr8 || node.Instruction == ARM64.Ldrsb32 || node.Instruction == ARM64.Ldrsb64 || node.Instruction == ARM64.Str8 ? 1
			: node.Instruction == ARM64.Ldr16 || node.Instruction == ARM64.Ldrsh32 || node.Instruction == ARM64.Ldrsh64 || node.Instruction == ARM64.Str16 ? 2
			: node.Instruction == ARM64.Ldr32 || node.Instruction == ARM64.Ldrsw64 || node.Instruction == ARM64.Str32 || node.Instruction == ARM64.FLdr32 || node.Instruction == ARM64.FStr32 ? 4
			: node.Instruction == ARM64.Ldr64 || node.Instruction == ARM64.Str64 || node.Instruction == ARM64.FLdr64 || node.Instruction == ARM64.FStr64 ? 8 : 0;
		if (scale == 0 || signed < -256 || signed > 255 && (signed < 0 || signed % scale != 0 || signed / scale > 4095))
			return false;

		// Keep the resolved stack operand: encoders accept IsOnStack and safepoint
		// discovery requires its identity and reference type for GC stack maps.
		return true;
	}
}
