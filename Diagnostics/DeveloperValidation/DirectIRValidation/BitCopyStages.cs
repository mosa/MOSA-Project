// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.Framework;
using Mosa.Utility.UnitTests;

namespace Mosa.Tests.DirectIRValidation;

public sealed class BitCopyOperations : DirectIRTestStage
{
    protected override int Rewrite()
    {
        var replacements = 0;

        foreach (var block in BasicBlocks)
        {
            for (var node = block.AfterFirst; !node.IsBlockEndInstruction; node = node.Next)
            {
                if (node.Instruction != IR.CallStatic || node.Operand1.Method.DeclaringType.FullName != "System.BitConverter")
                    continue;

                var instruction = node.Operand1.Method.Name switch
                {
                    "Int32BitsToSingle" => IR.BitCopy32ToR4,
                    "Int64BitsToDouble" => IR.BitCopy64ToR8,
                    "SingleToInt32Bits" => IR.BitCopyR4To32,
                    "DoubleToInt64Bits" => IR.BitCopyR8To64,
                    _ => null
                };

                if (instruction == null)
                    continue;

                node.SetInstruction(instruction, node.Result, node.Operand2);
                replacements++;
            }
        }

        var expected = Method.Name.EndsWith("RoundTrip", System.StringComparison.Ordinal) ? 2 : 1;
        if (replacements != expected)
            throw new System.InvalidOperationException($"Expected {expected} bit-copy operations; found {replacements}.");

        return replacements;
    }
}
