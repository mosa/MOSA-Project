// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.Framework;
using Mosa.Utility.UnitTests;

namespace Mosa.Tests.DirectIRValidation;

public sealed class VerifyPromotedParameters : DirectIRTestStage
{
    public override bool AfterParameterPromotion => true;

    protected override int Rewrite()
    {
        var loads = 0;
        var stores = 0;
        var replacements = 0;

        foreach (var block in BasicBlocks)
        {
            for (var node = block.AfterFirst; !node.IsBlockEndInstruction; node = node.Next)
            {
                if (node.Instruction == IR.LoadParam64)
                    loads++;
                else if (node.Instruction == IR.StoreParam64)
                    stores++;
                else if (node.Instruction == IR.Add64)
                {
                    node.SetInstruction(IR.Add64, node.Result, node.Operand2, node.Operand1);
                    replacements++;
                }
            }
        }

        if (loads != 2 || stores != 0)
            throw new System.InvalidOperationException($"Expected two initial parameter loads and no parameter stores; found {loads} loads and {stores} stores.");

        return replacements;
    }
}

public sealed class VerifyAddressTakenParameter : DirectIRTestStage
{
    public override bool AfterParameterPromotion => true;

    protected override int Rewrite()
    {
        var stores = 0;
        var addresses = 0;
        var replacements = 0;

        foreach (var block in BasicBlocks)
        {
            for (var node = block.AfterFirst; !node.IsBlockEndInstruction; node = node.Next)
            {
                if (node.Instruction == IR.StoreParam64)
                    stores++;
                else if (node.Instruction == IR.AddressOf && node.Operand1.IsParameter)
                    addresses++;
                else if (node.Instruction == IR.Add64)
                {
                    node.SetInstruction(IR.Add64, node.Result, node.Operand2, node.Operand1);
                    replacements++;
                }
            }
        }

        if (stores == 0 || addresses == 0)
            throw new System.InvalidOperationException("Expected the address-taken parameter to remain stack-backed.");

        return replacements;
    }
}
