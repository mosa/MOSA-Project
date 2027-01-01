// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System;
using Mosa.Compiler.Framework;
using Mosa.Compiler.Framework.Transforms.Optimizations.Manual.StrengthReduction;
using Mosa.Utility.UnitTests;

namespace Mosa.Tests.DirectIRValidation;

public sealed class SignedMagicDivision : DirectIRTestStage
{
    protected override int Rewrite()
    {
        var transform = new Transform();
        transform.SetMethodCompiler(MethodCompiler);
        var replacements = 0;

        foreach (var block in BasicBlocks)
        {
            for (var node = block.AfterFirst; !node.IsBlockEndInstruction; node = node.Next)
            {
                if (node.Instruction != IR.CallStatic || node.Operand1.Method.DeclaringType.FullName != "Mosa.UnitTests.Optimization.SignedMagicDivisionTests")
                    continue;

                var divisor = node.Operand1.Method.Name switch
                {
                    "By3" => 3,
                    "ByNegative3" => -3,
                    "By7" => 7,
                    "ByNegative7" => -7,
                    "By10" => 10,
                    "ByNegative10" => -10,
                    "ByNegative8" => -8,
                    _ => 0
                };
                if (divisor == 0)
                    continue;

                var result = node.Result;
                var dividend = node.Operand2;
                var context = new Context(node);
                context.SetInstruction(IR.DivSigned32, result, dividend, Operand.CreateConstant32(divisor));
                if (!DivSignedMagicNumber32.Instance.Match(context, transform))
                    throw new InvalidOperationException($"Signed magic division rejected {divisor}.");

                DivSignedMagicNumber32.Instance.Transform(context, transform);
                replacements++;
            }
        }

        if (replacements != 7)
            throw new InvalidOperationException($"Expected 7 signed magic divisions; found {replacements}.");

        return replacements;
    }
}
