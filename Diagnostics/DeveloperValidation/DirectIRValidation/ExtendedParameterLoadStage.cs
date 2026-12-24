// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.Framework;
using Mosa.Utility.UnitTests;

namespace Mosa.Tests.DirectIRValidation;

public class ExtendedParameterLoadStage : DirectIRTestStage
{
    protected virtual bool UseFullWidthLoad => false;

    protected override int Rewrite()
    {
        var instruction = Method.Name switch
        {
            "SignedByte" => IR.LoadParamSignExtend8x64,
            "SignedShort" => IR.LoadParamSignExtend16x64,
            "SignedInt" => IR.LoadParamSignExtend32x64,
            "UnsignedByte" => IR.LoadParamZeroExtend8x64,
            "UnsignedShort" => IR.LoadParamZeroExtend16x64,
            "UnsignedInt" => IR.LoadParamZeroExtend32x64,
            _ => throw new System.InvalidOperationException($"Unexpected test method: {Method.Name}")
        };
        var upperBits = Method.Name switch
        {
            "SignedByte" or "UnsignedByte" => ~0xFFUL,
            "SignedShort" or "UnsignedShort" => ~0xFFFFUL,
            _ => ~0xFFFFFFFFUL
        };
        var replacements = 0;

        foreach (var block in BasicBlocks)
        {
            for (var node = block.AfterFirst; !node.IsBlockEndInstruction; node = node.Next)
            {
                if (node.Instruction != IR.LoadParam64)
                    continue;

                var parameter = node.Operand1;
                var result = node.Result;
                var value = MethodCompiler.VirtualRegisters.Allocate64();
                var poisoned = MethodCompiler.VirtualRegisters.Allocate64();
                var context = new Context(node);

                context.SetInstruction(IR.LoadParam64, value, parameter);
                context.AppendInstruction(IR.Xor64, poisoned, value, Operand.CreateConstant64(upperBits));
                context.AppendInstruction(IR.StoreParam64, null, parameter, poisoned);
                context.AppendInstruction(UseFullWidthLoad ? IR.LoadParam64 : instruction, result, parameter);
                node = context.Node;
                replacements++;
            }
        }

        if (replacements != 1)
            throw new System.InvalidOperationException($"Expected one parameter load; found {replacements}.");

        return replacements;
    }
}

public sealed class FullWidthParameterLoadControl : ExtendedParameterLoadStage
{
    protected override bool UseFullWidthLoad => true;
}
