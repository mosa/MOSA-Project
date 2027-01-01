// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.Framework;

namespace Mosa.Compiler.x86.Intrinsic;

/// <summary>
/// Intrinsic Methods
/// </summary>
internal static partial class IntrinsicMethods
{
	[IntrinsicMethod("Mosa.Compiler.x86.Intrinsic::InterruptReturn")]
	private static void InterruptReturn(Context context, Transform transform)
	{
		var v0 = context.Operand1;

		var esp = transform.PhysicalRegisters.Allocate32(CPURegister.ESP);

		context.SetInstruction(X86.Mov32, esp, v0);
		var returnContext = new Context(context.Node);

		// future - common code (refactor opportunity)
		context.GotoNext();

		// Remove all remaining instructions in block and clear next block list
		while (!context.IsBlockEndInstruction)
		{
			if (!context.IsEmpty)
			{
				context.Empty();
			}
			context.GotoNext();
		}

		var nextBlocks = context.Block.NextBlocks;

		foreach (var next in nextBlocks)
		{
			next.PreviousBlocks.Remove(context.Block);
		}

		nextBlocks.Clear();
		AppendInterruptRestore(returnContext, transform);
	}
}
