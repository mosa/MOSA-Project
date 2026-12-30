// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.Framework.Transforms.Optimizations.Auto.Simplification;
using Mosa.Compiler.Framework.Transforms.Optimizations.Auto.StrengthReduction;
using Xunit;

namespace Mosa.Compiler.Framework.xUnit;

public class OptimizationRuleRegressionTests
{
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void XorCancellationRequiresTwoXors(bool is64)
	{
		BaseTransform[] transforms = is64
			? [Xor64Double.Instance, Xor64Double_v1.Instance, Xor64Double_v2.Instance, Xor64Double_v3.Instance]
			: [Xor32Double.Instance, Xor32Double_v1.Instance, Xor32Double_v2.Instance, Xor32Double_v3.Instance];

		for (var variant = 0; variant < transforms.Length; variant++)
		{
			foreach (var useOr in new[] { false, true })
			{
				var blocks = new BasicBlocks();
				var registers = new VirtualRegisters(!is64);
				var repeated = is64 ? registers.Allocate64() : registers.Allocate32();
				var other = is64 ? registers.Allocate64() : registers.Allocate32();
				var inner = is64 ? registers.Allocate64() : registers.Allocate32();
				var result = is64 ? registers.Allocate64() : registers.Allocate32();
				var xor = is64 ? IR.Xor64 : IR.Xor32;
				var or = is64 ? IR.Or64 : IR.Or32;
				var innerInstruction = useOr ? or : xor;
				var node = blocks.CreateBlock().AfterFirst;
				node.SetInstruction(innerInstruction, inner, variant >= 2 ? other : repeated, variant >= 2 ? repeated : other);
				var context = new Context(node);
				context.AppendInstruction(xor, result, variant % 2 == 0 ? inner : repeated, variant % 2 == 0 ? repeated : inner);

				Assert.Equal(!useOr, transforms[variant].Match(context, null));
				if (!useOr)
				{
					transforms[variant].Transform(context, null);
					Assert.Same(is64 ? IR.Move64 : IR.Move32, context.Instruction);
					Assert.Same(result, context.Result);
					Assert.Same(other, context.Operand1);
				}
			}
		}
	}

	[Theory]
	[InlineData(false, false)]
	[InlineData(false, true)]
	[InlineData(true, false)]
	[InlineData(true, true)]
	public void ShiftedBitwiseMasksAreRemovedOnlyWhenTheyCannotAffectResult(bool is64, bool left)
	{
		var transforms = GetShiftTransforms(is64, left);
		var width = is64 ? 64 : 32;
		ulong allBits = is64 ? ulong.MaxValue : uint.MaxValue;
		ulong[] masks = [0, 1, 2, 0x40308000, 0x80000000, 0xFFFFFFFF, 0x8000000000000000, ulong.MaxValue];
		int[] counts = [0, 1, 11, 15, 30, 31, 32, 33, 62, 63, 64, 65];

		for (var operation = 0; operation < 3; operation++)
		{
			for (var variant = 0; variant < 2; variant++)
			{
				foreach (var rawMask in masks)
				{
					foreach (var count in counts)
					{
						var mask = rawMask & allBits;
						var relevant = operation == 0 ? (~mask & allBits) : mask;
						var shifted = left ? (relevant << count) & allBits : relevant >> count;
						var expected = count < width && shifted == 0;
						var blocks = new BasicBlocks();
						var registers = new VirtualRegisters(!is64);
						var value = is64 ? registers.Allocate64() : registers.Allocate32();
						var inner = is64 ? registers.Allocate64() : registers.Allocate32();
						var result = is64 ? registers.Allocate64() : registers.Allocate32();
						var constant = is64 ? Operand.CreateConstant64(mask) : Operand.CreateConstant32((uint)mask);
						var amount = Operand.CreateConstant32(count);
						var bitwise = operation == 0 ? (is64 ? IR.And64 : IR.And32) : operation == 1 ? (is64 ? IR.Or64 : IR.Or32) : (is64 ? IR.Xor64 : IR.Xor32);
						var shift = left ? (is64 ? IR.ShiftLeft64 : IR.ShiftLeft32) : (is64 ? IR.ShiftRight64 : IR.ShiftRight32);
						var node = blocks.CreateBlock().AfterFirst;
						node.SetInstruction(bitwise, inner, variant == 0 ? value : constant, variant == 0 ? constant : value);
						var context = new Context(node);
						context.AppendInstruction(shift, result, inner, amount);
						var transform = transforms[operation, variant];

						Assert.Same(shift, transform.Instruction);
						Assert.Equal(expected, transform.Match(context, null));
						if (expected)
						{
							transform.Transform(context, null);
							Assert.Same(shift, context.Instruction);
							Assert.Same(result, context.Result);
							Assert.Same(value, context.Operand1);
							Assert.Same(amount, context.Operand2);
						}
					}
				}
			}
		}
	}

	[Theory]
	[InlineData(false, false)]
	[InlineData(false, true)]
	[InlineData(true, false)]
	[InlineData(true, true)]
	public void ShiftedBitwiseMasksRejectUnresolvedAndOversizedConstants(bool is64, bool left)
	{
		var transforms = GetShiftTransforms(is64, left);
		for (var operation = 0; operation < 3; operation++)
		{
			for (var variant = 0; variant < 2; variant++)
			{
				for (var invalid = 0; invalid < 3; invalid++)
				{
					var blocks = new BasicBlocks();
					var registers = new VirtualRegisters(!is64);
					var value = is64 ? registers.Allocate64() : registers.Allocate32();
					var inner = is64 ? registers.Allocate64() : registers.Allocate32();
					var result = is64 ? registers.Allocate64() : registers.Allocate32();
					var mask = invalid == 0 ? Operand.CreateLabel("mask", !is64) : is64 ? Operand.CreateConstant64(operation == 0 ? ulong.MaxValue : 0) : Operand.CreateConstant32(operation == 0 ? uint.MaxValue : 0);
					var count = invalid == 1 ? Operand.CreateLabel("count", true) : invalid == 2 ? Operand.CreateConstant64(0x100000000) : Operand.CreateConstant32(1);
					var bitwise = operation == 0 ? (is64 ? IR.And64 : IR.And32) : operation == 1 ? (is64 ? IR.Or64 : IR.Or32) : (is64 ? IR.Xor64 : IR.Xor32);
					var shift = left ? (is64 ? IR.ShiftLeft64 : IR.ShiftLeft32) : (is64 ? IR.ShiftRight64 : IR.ShiftRight32);
					var node = blocks.CreateBlock().AfterFirst;
					node.SetInstruction(bitwise, inner, variant == 0 ? value : mask, variant == 0 ? mask : value);
					var context = new Context(node);
					context.AppendInstruction(shift, result, inner, count);

					Assert.False(transforms[operation, variant].Match(context, null));
				}
			}
		}
	}

	private static BaseTransform[,] GetShiftTransforms(bool is64, bool left)
	{
		if (is64 && left)
			return new BaseTransform[,] { { ShiftLeft64UselessAnd64.Instance, ShiftLeft64UselessAnd64_v1.Instance }, { ShiftLeft64UselessOr64.Instance, ShiftLeft64UselessOr64_v1.Instance }, { ShiftLeft64UselessXor64.Instance, ShiftLeft64UselessXor64_v1.Instance } };
		if (is64)
			return new BaseTransform[,] { { ShiftRight64UselessAnd64.Instance, ShiftRight64UselessAnd64_v1.Instance }, { ShiftRight64UselessOr64.Instance, ShiftRight64UselessOr64_v1.Instance }, { ShiftRight64UselessXor64.Instance, ShiftRight64UselessXor64_v1.Instance } };
		if (left)
			return new BaseTransform[,] { { ShiftLeft32UselessAnd32.Instance, ShiftLeft32UselessAnd32_v1.Instance }, { ShiftLeft32UselessOr32.Instance, ShiftLeft32UselessOr32_v1.Instance }, { ShiftLeft32UselessXor32.Instance, ShiftLeft32UselessXor32_v1.Instance } };
		return new BaseTransform[,] { { ShiftRight32UselessAnd32.Instance, ShiftRight32UselessAnd32_v1.Instance }, { ShiftRight32UselessOr32.Instance, ShiftRight32UselessOr32_v1.Instance }, { ShiftRight32UselessXor32.Instance, ShiftRight32UselessXor32_v1.Instance } };
	}
}
