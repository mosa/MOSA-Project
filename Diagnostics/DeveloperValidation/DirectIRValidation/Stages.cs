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

public sealed class ArithmeticFlags : DirectIRTestStage
{
    protected override int Rewrite()
    {
        var replacements = 0;
        foreach (var block in BasicBlocks)
        {
            for (var node = block.AfterFirst; !node.IsBlockEndInstruction; node = node.Next)
            {
                if (node.Instruction != IR.CallStatic || node.Operand1.Method.DeclaringType.FullName != "Mosa.UnitTests.Optimization.ArithmeticFlagReferenceTests")
                    continue;

                var name = node.Operand1.Method.Name;
                var instruction = name switch
                {
                    "AddCarry32" => IR.AddCarryOut32,
                    "AddOverflow32" => IR.AddOverflowOut32,
                    "SubCarry32" => IR.SubCarryOut32,
                    "SubOverflow32" => IR.SubOverflowOut32,
                    "MulCarry32" => IR.MulCarryOut32,
                    "MulOverflow32" => IR.MulOverflowOut32,
                    "AddCarry64" => IR.AddCarryOut64,
                    "AddOverflow64" => IR.AddOverflowOut64,
                    "SubCarry64" => IR.SubCarryOut64,
                    "SubOverflow64" => IR.SubOverflowOut64,
                    "MulCarry64" => IR.MulCarryOut64,
                    "MulOverflow64" => IR.MulOverflowOut64,
                    _ => throw new System.InvalidOperationException($"Unexpected arithmetic reference method: {name}")
                };
                var flag = node.Result;
                var left = node.Operand2;
                var right = node.Operand3;
                var result = name.EndsWith("64", System.StringComparison.Ordinal) ? MethodCompiler.VirtualRegisters.Allocate64() : MethodCompiler.VirtualRegisters.Allocate32();
                node.SetInstruction2(instruction, result, flag, left, right);
                replacements++;
            }
        }

        if (replacements != 12)
            throw new System.InvalidOperationException($"Expected 12 arithmetic flag operations; found {replacements}.");

        return replacements;
    }
}

public sealed class UnsignedHighProduct : DirectIRTestStage
{
    protected override int Rewrite()
    {
        var replacements = 0;
        foreach (var block in BasicBlocks)
        {
            for (var node = block.AfterFirst; !node.IsBlockEndInstruction; node = node.Next)
            {
                if (node.Instruction != IR.CallStatic || node.Operand1.Method.Name != "UnsignedHigh64"
                    || node.Operand1.Method.DeclaringType.FullName != "Mosa.UnitTests.Optimization.ArithmeticFlagReferenceTests")
                    continue;

                node.SetInstruction(IR.MulHu64, node.Result, node.Operand2, node.Operand3);
                replacements++;
            }
        }

        return replacements;
    }
}

public sealed class NotAStage
{
}
