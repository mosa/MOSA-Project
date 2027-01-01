// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.Common.Exceptions;
using Mosa.Compiler.Framework;

namespace Mosa.Compiler.ARM32.Stages;

public sealed class CpuFeatureLegalizationStage : BaseMethodCompilerStage
{
	protected override void Run()
	{
		var features = Compiler.CpuFeatures;

		foreach (var block in BasicBlocks)
		{
			for (var node = block.AfterFirst; !node.IsBlockEndInstruction; node = node.Next)
			{
				var context = new Context(node);

				if (!CpuFeatures.Contains(features, CpuFeature.MovwMovt))
				{
					if (node.Instruction == ARM32.Movw)
					{
						if (node.Operand1.IsUnresolvedConstant)
						{
							var next = node.Next;
							if (next.Instruction != ARM32.Movt || next.Result.Register != node.Result.Register || next.Operand1.Register != node.Result.Register || next.Operand2 != node.Operand1 || next.ConditionCode != node.ConditionCode)
								throw new CompilerException($"ARMv6 symbolic load requires an adjacent MOVW/MOVT pair: {node}");

							next.SetNop();
						}

						context.ReplaceInstruction(Armv6ConstantInstruction.Low);
					}
					else if (node.Instruction == ARM32.Movt)
					{
						context.ReplaceInstruction(Armv6ConstantInstruction.High);
					}
				}

				if (!CpuFeatures.Contains(features, CpuFeature.Barriers))
				{
					if (node.Instruction == ARM32.Dmb)
						context.ReplaceInstruction(Armv6BarrierInstruction.Dmb);
					else if (node.Instruction == ARM32.Dsb)
						context.ReplaceInstruction(Armv6BarrierInstruction.Dsb);
					else if (node.Instruction == ARM32.Isb)
						context.ReplaceInstruction(Armv6BarrierInstruction.Isb);
				}

				if (!CpuFeatures.Contains(features, CpuFeature.Clrex) && node.Instruction == ARM32.Clrex)
					context.ReplaceInstruction(Armv6ClearExclusiveInstruction.Instance);
			}
		}
	}
}
