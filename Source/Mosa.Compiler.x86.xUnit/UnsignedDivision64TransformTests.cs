// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Reflection;
using System.Runtime.CompilerServices;
using Mosa.Compiler.Framework;
using Mosa.Compiler.Framework.Transforms.Optimizations.Manual.StrengthReduction;
using Xunit;

namespace Mosa.Compiler.x86.xUnit;

public sealed class UnsignedDivision64TransformTests
{
	[Theory]
	[InlineData(1000000UL)]
	[InlineData(7UL)]
	public void ConstantDivisionProducesMultiplyHighAndShift(ulong divisor)
	{
		var (context, transform, dividend) = CreateDivision(IR.DivUnsigned64, Operand.CreateConstant64(divisor));
		var optimization = DivUnsignedMagicNumber64.Instance;
		var first = context.Node;

		Assert.True(optimization.Match(context, transform));
		optimization.Transform(context, transform);
		context = new Context(first);

		Assert.Same(IR.MulHu64, context.Instruction);
		Assert.Same(dividend, context.Operand1);
		Assert.Contains(Instructions(context), instruction => instruction == IR.ShiftRight64);
		Assert.DoesNotContain(Instructions(context), instruction => instruction == IR.DivUnsigned64);
	}

	[Theory]
	[InlineData(1000000UL)]
	[InlineData(7UL)]
	public void ConstantRemainderUsesOptimizableQuotient(ulong divisor)
	{
		var (context, transform, _) = CreateDivision(IR.RemUnsigned64, Operand.CreateConstant64(divisor));
		var remainder = RemUnsignedMagicNumber64.Instance;
		var first = context.Node;

		Assert.True(remainder.Match(context, transform));
		remainder.Transform(context, transform);
		context = new Context(first);
		Assert.Same(IR.DivUnsigned64, context.Instruction);
		Assert.True(DivUnsignedMagicNumber64.Instance.Match(context, transform));
		DivUnsignedMagicNumber64.Instance.Transform(context, transform);
		context = new Context(first);

		Assert.Contains(Instructions(context), instruction => instruction == IR.MulHu64);
		Assert.Contains(Instructions(context), instruction => instruction == IR.MulUnsigned64);
		Assert.Contains(Instructions(context), instruction => instruction == IR.Sub64);
		Assert.DoesNotContain(Instructions(context), instruction => instruction == IR.RemUnsigned64);
	}

	[Theory]
	[InlineData(10UL)]
	[InlineData(7UL)]
	public void ExistingQuotientTakesPrecedenceOverFallback(ulong divisor)
	{
		var constant = Operand.CreateConstant64(divisor);
		var (division, transform, dividend) = CreateDivision(IR.DivUnsigned64, constant);
		var quotient = division.Result;
		division.InsertBefore().SetInstruction(IR.Load64, dividend, transform.VirtualRegisters.Allocate32(), Operand.Constant32_0);
		var first = division.Node;
		DivUnsignedMagicNumber64.Instance.Transform(division, transform);
		division.AppendInstruction(IR.RemUnsigned64, transform.VirtualRegisters.Allocate64(), dividend, constant);
		var remainderNode = division.Node;

		Assert.True(RemUnsignedMagicNumber64.Instance.Match(division, transform));
		RemUnsignedMagicNumber64.Instance.Transform(division, transform);

		Assert.Same(IR.MulUnsigned64, remainderNode.Instruction);
		Assert.Same(quotient, remainderNode.Operand1);
		Assert.DoesNotContain(Instructions(new Context(first)), instruction => instruction == IR.DivUnsigned64 || instruction == IR.RemUnsigned64);
	}

	[Fact]
	public void VariableDivisorIsLeftForRuntimeCall()
	{
		var divisor = new VirtualRegisters(true).Allocate64();
		var (context, transform, _) = CreateDivision(IR.DivUnsigned64, divisor);

		Assert.False(DivUnsignedMagicNumber64.Instance.Match(context, transform));
		Assert.True(Transforms.RuntimeCall.DivUnsigned64.Instance.Match(context, transform));
	}

	[Theory]
	[InlineData(0UL)]
	[InlineData(1UL)]
	[InlineData(2UL)]
	[InlineData(8UL)]
	public void SpecialDivisorsAreNotClaimed(ulong divisor)
	{
		var (division, transform, _) = CreateDivision(IR.DivUnsigned64, Operand.CreateConstant64(divisor));
		var (remainder, remainderTransform, _) = CreateDivision(IR.RemUnsigned64, Operand.CreateConstant64(divisor));

		Assert.False(DivUnsignedMagicNumber64.Instance.Match(division, transform));
		Assert.False(RemUnsignedMagicNumber64.Instance.Match(remainder, remainderTransform));
	}

	[Fact]
	public void X86RegistersMultiplyHighLowering()
	{
		Assert.True(new Architecture().SupportsUnsignedMultiplyHigh64);
		Assert.Contains(Transforms.BaseIR.MulHu64.Instance, Transforms.BaseIR.IRTransforms.List);
	}

	private static (Context Context, Transform Transform, Operand Dividend) CreateDivision(BaseInstruction instruction, Operand divisor)
	{
		var registers = new VirtualRegisters(true);
		var dividend = registers.Allocate64();
		var result = registers.Allocate64();
		var context = new Context(new BasicBlocks().CreateBlock().AfterFirst);
		var transform = new Transform();
		var compiler = (Framework.Compiler)RuntimeHelpers.GetUninitializedObject(typeof(Framework.Compiler));

		typeof(Framework.Compiler).GetField("<Architecture>k__BackingField", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(compiler, new Architecture());
		typeof(Transform).GetProperty(nameof(Transform.Compiler)).SetValue(transform, compiler);
		typeof(Transform).GetProperty(nameof(Transform.Is32BitPlatform)).SetValue(transform, true);
		typeof(Transform).GetProperty(nameof(Transform.VirtualRegisters)).SetValue(transform, registers);
		context.SetInstruction(instruction, result, dividend, divisor);

		return (context, transform, dividend);
	}

	private static IEnumerable<BaseInstruction> Instructions(Context context)
	{
		for (var node = context.Node; !node.IsBlockEndInstruction; node = node.Next)
			if (!node.IsEmptyOrNop)
				yield return node.Instruction;
	}
}
