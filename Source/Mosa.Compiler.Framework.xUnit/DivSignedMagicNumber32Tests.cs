// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.Framework.Transforms.Optimizations.Manual.StrengthReduction;
using Xunit;

namespace Mosa.Compiler.Framework.xUnit;

public class DivSignedMagicNumber32Tests
{
	[Theory]
	[InlineData(0)]
	[InlineData(1)]
	[InlineData(-1)]
	[InlineData(2)]
	[InlineData(-2)]
	[InlineData(8)]
	[InlineData(int.MinValue)]
	public void RejectsUnsupportedDivisors(int divisor)
	{
		var (context, transform, _, _) = CreateDivision(divisor);

		Assert.False(DivSignedMagicNumber32.Instance.Match(context, transform));
	}

	[Fact]
	public void RejectsConstantDividendAndVariableDivisor()
	{
		var (context, transform, dividend, _) = CreateDivision(7);
		context.Operand1 = Operand.CreateConstant32(42);
		Assert.False(DivSignedMagicNumber32.Instance.Match(context, transform));

		context.Operand1 = dividend;
		context.Operand2 = transform.VirtualRegisters.Allocate32();
		Assert.False(DivSignedMagicNumber32.Instance.Match(context, transform));
	}

	[Fact]
	public void GeneratedInstructionsMatchSignedDivision()
	{
		var random = new Random(92731);
		var divisors = new List<int> { 3, -3, 7, -7, 10, -10, -8, 31, -31, int.MaxValue, int.MinValue + 1 };

		for (var index = 0; index < 512; index++)
		{
			var divisor = (int)random.NextInt64(int.MinValue + 1L, (long)int.MaxValue + 1);
			if (divisor < -2 || (divisor > 2 && !System.Numerics.BitOperations.IsPow2((uint)divisor)))
				divisors.Add(divisor);
		}

		foreach (var divisor in divisors)
		{
			var (context, transform, dividend, result) = CreateDivision(divisor);
			Assert.True(DivSignedMagicNumber32.Instance.Match(context, transform), $"Divisor {divisor} was rejected.");

			var first = context.Node;
			DivSignedMagicNumber32.Instance.Transform(context, transform);
			var values = new List<int> { int.MinValue, int.MinValue + 1, -101, -11, -1, 0, 1, 11, 101, int.MaxValue, divisor, divisor - 1, divisor + 1 };
			for (var index = 0; index < 128; index++)
				values.Add((int)random.NextInt64(int.MinValue, (long)int.MaxValue + 1));

			foreach (var value in values)
				Assert.Equal(value / divisor, Evaluate(first, dividend, result, value));
		}
	}

	private static (Context context, Transform transform, Operand dividend, Operand result) CreateDivision(int divisor)
	{
		var block = new BasicBlocks().CreateBlock();
		var registers = new VirtualRegisters(true);
		var dividend = registers.Allocate32();
		var result = registers.Allocate32();
		var context = new Context(block.AfterFirst);
		context.SetInstruction(IR.DivSigned32, result, dividend, Operand.CreateConstant32(divisor));
		var transform = new Transform();
		typeof(Transform).GetProperty(nameof(Transform.VirtualRegisters)).SetValue(transform, registers);

		return (context, transform, dividend, result);
	}

	private static int Evaluate(Node first, Operand dividend, Operand result, int input)
	{
		var values = new Dictionary<Operand, uint> { [dividend] = unchecked((uint)input) };
		uint Read(Operand operand) => operand.IsResolvedConstant ? operand.ConstantUnsigned32 : values[operand];

		for (var node = first; !node.IsBlockEndInstruction; node = node.Next)
		{
			var left = Read(node.Operand1);
			var right = node.OperandCount > 1 ? Read(node.Operand2) : 0;
			uint value;
			if (node.Instruction == IR.MulHu32)
				value = (uint)(((ulong)left * right) >> 32);
			else if (node.Instruction == IR.MulHs32)
				value = unchecked((uint)(((long)(int)left * (int)right) >> 32));
			else if (node.Instruction == IR.Add32)
				value = unchecked(left + right);
			else if (node.Instruction == IR.Sub32)
				value = unchecked(left - right);
			else if (node.Instruction == IR.And32)
				value = left & right;
			else if (node.Instruction == IR.ArithShiftRight32)
				value = unchecked((uint)((int)left >> (int)right));
			else if (node.Instruction == IR.ShiftRight32)
				value = left >> (int)right;
			else if (node.Instruction == IR.Move32)
				value = left;
			else
				throw new InvalidOperationException($"Unexpected instruction: {node.Instruction}");

			values[node.Result] = value;
		}

		return unchecked((int)values[result]);
	}
}
