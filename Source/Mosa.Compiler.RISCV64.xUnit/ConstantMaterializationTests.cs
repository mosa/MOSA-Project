// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.Framework;
using Xunit;
using RV = Mosa.Compiler.RISCV64.RISCV64;
using Register = Mosa.Compiler.RISCV64.CPURegister;

namespace Mosa.Compiler.RISCV64.xUnit;

public sealed class ConstantMaterializationTests
{
	[Theory]
	[InlineData(0UL)]
	[InlineData(1UL)]
	[InlineData(0xFFFFFFFFFFFFFFFFUL)]
	[InlineData(2047UL)]
	[InlineData(2048UL)]
	[InlineData(0xFFFFFFFFFFFFF800UL)]
	[InlineData(0xFFFFFFFFFFFFF7FFUL)]
	[InlineData(0x12345678UL)]
	[InlineData(0x123456789ABCDEF0UL)]
	[InlineData(0x7FFFFFFFFFFFFFFFUL)]
	[InlineData(0x8000000000000000UL)]
	[InlineData(0xFFFFFFFF00000000UL)]
	[InlineData(0x00000000FFFFFFFFUL)]
	[InlineData(0x00000000D00DFEEDUL)]
	public void ConstantExpansion_EvaluatesToOriginalValue(ulong value)
	{
		Assert.Equal(value, Evaluate(value));
	}

	[Fact]
	public void ConstantExpansion_EvaluatesDeterministicRandomValues()
	{
		var random = new Random(0x52495343);
		for (var index = 0; index < 10000; index++)
		{
			var value = ((ulong)random.NextInt64() << 32) | (uint)random.NextInt64();
			Assert.Equal(value, Evaluate(value));
		}
	}

	private static ulong Evaluate(ulong value)
	{
		var blocks = new BasicBlocks();
		var block = blocks.CreateBlock();
		var context = new Context(block.AfterFirst);
		var destination = new PhysicalRegisters(false).Allocate64(Register.A0);
		new Architecture().InsertMoveInstruction(context, destination, Operand.CreateConstant64(value));

		ulong result = 0;
		var count = 0;
		for (var node = block.First.Next; !node.IsBlockEndInstruction; node = node.Next)
		{
			if (node.IsEmptyOrNop)
				continue;
			count++;
			if (node.Instruction == RV.Addi)
			{
				var source = node.Operand1.Register == Register.Zero ? 0 : result;
				result = unchecked(source + (ulong)node.Operand2.ConstantSigned64);
			}
			else if (node.Instruction == RV.Slli)
			{
				result <<= (int)node.Operand2.ConstantUnsigned64;
			}
			else if (node.Instruction == RV.Lui)
			{
				result = unchecked((ulong)(int)(node.Operand1.ConstantUnsigned64 << 12));
			}
			else if (node.Instruction == RV.Add)
			{
				result = unchecked(result + result);
			}
			else
			{
				throw new InvalidOperationException($"Unexpected instruction {node.Instruction}");
			}
		}

		Assert.InRange(count, 1, 11);
		return result;
	}
}
