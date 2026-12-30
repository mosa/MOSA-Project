// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.MosaTypeSystem;

namespace Mosa.Compiler.Framework.Stages;

/// <summary>
/// Computes the reachable instruction offsets in a CIL method body.
/// </summary>
public static class CILReachability
{
	public static HashSet<int> FindReachableOffsets(IList<MosaInstruction> code, IList<MosaExceptionHandler> handlers)
	{
		var reachable = new HashSet<int>();

		if (code.Count == 0)
			return reachable;

		var offsets = new Dictionary<int, int>(code.Count);
		for (var index = 0; index < code.Count; index++)
			offsets.Add(code[index].Offset, index);

		var pending = new Stack<int>();
		pending.Push(0);

		foreach (var handler in handlers)
		{
			if (handler.HandlerStart != 0 && offsets.TryGetValue(handler.HandlerStart, out var handlerIndex))
				pending.Push(handlerIndex);

			if (handler.FilterStart.HasValue && offsets.TryGetValue(handler.FilterStart.Value, out var filterIndex))
				pending.Push(filterIndex);
		}

		while (pending.Count > 0)
		{
			var index = pending.Pop();

			while (index >= 0 && index < code.Count && reachable.Add(code[index].Offset))
			{
				var instruction = code[index];
				var opcode = (CILOpCode)instruction.OpCode;

				if (opcode == CILOpCode.Br || opcode == CILOpCode.Br_s || opcode == CILOpCode.Leave || opcode == CILOpCode.Leave_s)
				{
					index = offsets[(int)instruction.Operand];
					continue;
				}

				if (IsBranch(opcode))
					pending.Push(offsets[(int)instruction.Operand]);

				if (opcode == CILOpCode.Switch)
				{
					foreach (var target in (int[])instruction.Operand)
						pending.Push(offsets[target]);
				}

				if (IsUnconditionalControlFlow(opcode))
					break;

				index++;
			}
		}

		return reachable;
	}

	private static bool IsBranch(CILOpCode opcode)
	{
		return opcode switch
		{
			CILOpCode.Beq => true,
			CILOpCode.Beq_s => true,
			CILOpCode.Bge => true,
			CILOpCode.Bge_s => true,
			CILOpCode.Bge_un => true,
			CILOpCode.Bge_un_s => true,
			CILOpCode.Bgt => true,
			CILOpCode.Bgt_s => true,
			CILOpCode.Bgt_un => true,
			CILOpCode.Bgt_un_s => true,
			CILOpCode.Ble => true,
			CILOpCode.Ble_s => true,
			CILOpCode.Ble_un => true,
			CILOpCode.Ble_un_s => true,
			CILOpCode.Blt => true,
			CILOpCode.Blt_s => true,
			CILOpCode.Blt_un => true,
			CILOpCode.Blt_un_s => true,
			CILOpCode.Bne_un => true,
			CILOpCode.Bne_un_s => true,
			CILOpCode.Brfalse => true,
			CILOpCode.Brfalse_s => true,
			CILOpCode.Brtrue => true,
			CILOpCode.Brtrue_s => true,
			_ => false,
		};
	}

	private static bool IsUnconditionalControlFlow(CILOpCode opcode)
	{
		return opcode == CILOpCode.Leave
			|| opcode == CILOpCode.Leave_s
			|| opcode == CILOpCode.Endfilter
			|| opcode == CILOpCode.Endfinally
			|| opcode == CILOpCode.Jmp
			|| opcode == CILOpCode.Br
			|| opcode == CILOpCode.Br_s
			|| opcode == CILOpCode.Ret
			|| opcode == CILOpCode.Throw
			|| opcode == CILOpCode.Rethrow;
	}
}
