// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.Framework;
using Mosa.Utility.UnitTests;

namespace Mosa.Tests.DirectIRValidation;

public sealed class SwapAddOperands : DirectIRTestStage
{
    protected override int Rewrite()
    {
        var replacements = 0;
        foreach (var block in BasicBlocks)
        {
            for (var node = block.AfterFirst; !node.IsBlockEndInstruction; node = node.Next)
            {
                if (node.Instruction != IR.Add32)
                    continue;

                var result = node.Result;
                var left = node.Operand1;
                var right = node.Operand2;
                node.SetInstruction(IR.Add32, result, right, left);
                replacements++;
            }
        }

        return replacements;
    }
}

public sealed class ReplaceAddWithSubtract : DirectIRTestStage
{
    protected override int Rewrite()
    {
        var replacements = 0;
        foreach (var block in BasicBlocks)
        {
            for (var node = block.AfterFirst; !node.IsBlockEndInstruction; node = node.Next)
            {
                if (node.Instruction != IR.Add32)
                    continue;

                node.SetInstruction(IR.Sub32, node.Result, node.Operand1, node.Operand2);
                replacements++;
            }
        }

        return replacements;
    }
}

public sealed class NoReplacements : DirectIRTestStage
{
    protected override int Rewrite() => 0;
}

public sealed class ThrowingStage : DirectIRTestStage
{
    protected override int Rewrite() => throw new System.InvalidOperationException("Direct IR validation exception");
}

public sealed class MissingTransformation : DirectIRTestStage
{
    private sealed class UnloweredInstruction : BaseInstruction
    {
        public UnloweredInstruction() : base(1, 2) { }
        public override bool HasUnspecifiedSideEffect => true;
    }

    protected override int Rewrite()
    {
        foreach (var block in BasicBlocks)
        {
            for (var node = block.AfterFirst; !node.IsBlockEndInstruction; node = node.Next)
            {
                if (node.Instruction != IR.Add32)
                    continue;

                node.SetInstruction(new UnloweredInstruction(), node.Result, node.Operand1, node.Operand2);
                return 1;
            }
        }

        return 0;
    }
}

public sealed class NotAStage
{
}
