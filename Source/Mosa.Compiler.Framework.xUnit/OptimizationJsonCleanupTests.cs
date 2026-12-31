// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Text.Json;
using Mosa.Compiler.Framework.Transforms.Optimizations.Auto.Algebraic;
using Mosa.Compiler.Framework.Transforms.Optimizations.Auto.StrengthReduction;
using Mosa.Compiler.Framework.Transforms.Optimizations.Auto.Useless;
using Xunit;
using ConstantFolding = Mosa.Compiler.Framework.Transforms.Optimizations.Auto.ConstantFolding;
using Simplification = Mosa.Compiler.Framework.Transforms.Optimizations.Auto.Simplification;

namespace Mosa.Compiler.Framework.xUnit;

public sealed class OptimizationJsonCleanupTests
{
	[Fact]
	public void OptimizationExpressionsHaveBalancedParentheses()
	{
		var directory = new DirectoryInfo(AppContext.BaseDirectory);

		while (directory != null && !File.Exists(Path.Combine(directory.FullName, "Mosa.sln")))
			directory = directory.Parent;

		Assert.True(directory != null, "Could not locate the MOSA repository root.");
		var files = Directory.GetFiles(Path.Combine(directory.FullName, "Source", "Data"), "*Optimizations*.json");
		Assert.NotEmpty(files);

		foreach (var file in files)
		{
			using var json = JsonDocument.Parse(File.ReadAllText(file));
			if (Path.GetFileName(file).StartsWith("X64-", StringComparison.Ordinal))
				Assert.Equal("x64", json.RootElement.GetProperty("Family").GetString());

			foreach (var rule in json.RootElement.GetProperty("Optimizations").EnumerateArray())
			{
				foreach (var field in new[] { "Expression", "Result", "Result2" })
				{
					if (!rule.TryGetProperty(field, out var expression))
						continue;

					var text = expression.GetString();
					var depth = 0;
					foreach (var character in text)
					{
						if (character == '(')
							depth++;
						else if (character == ')')
							depth--;

						Assert.True(depth >= 0, $"Unexpected closing parenthesis in {file}: {text}");
					}

					Assert.True(depth == 0, $"Unclosed parenthesis in {file}: {text}");
				}
			}
		}
	}

	[Theory]
	[InlineData(false, false, false)]
	[InlineData(false, false, true)]
	[InlineData(false, true, false)]
	[InlineData(false, true, true)]
	[InlineData(true, false, false)]
	[InlineData(true, false, true)]
	[InlineData(true, true, false)]
	[InlineData(true, true, true)]
	public void UnsignedSquareIdentityAcceptsBothCrossTermMultiplyKinds(bool wide, bool subtract, bool signedCrossTerm)
	{
		var registers = new VirtualRegisters(!wide);
		Operand Allocate() => wide ? registers.Allocate64() : registers.Allocate32();
		var a = Allocate();
		var b = Allocate();
		var aa = Allocate();
		var bb = Allocate();
		var ab = Allocate();
		var sum = Allocate();
		var doubled = Allocate();
		var result = Allocate();
		var multiply = wide ? IR.MulUnsigned64 : IR.MulUnsigned32;
		var crossMultiply = signedCrossTerm ? (wide ? IR.MulSigned64 : IR.MulSigned32) : multiply;
		var add = wide ? IR.Add64 : IR.Add32;
		var sub = wide ? IR.Sub64 : IR.Sub32;
		var context = new Context(new BasicBlocks().CreateBlock().AfterFirst);
		context.SetInstruction(multiply, aa, a, a);
		context.AppendInstruction(multiply, bb, b, b);
		context.AppendInstruction(crossMultiply, ab, a, b);
		context.AppendInstruction(add, sum, aa, bb);
		context.AppendInstruction(wide ? IR.ShiftLeft64 : IR.ShiftLeft32, doubled, ab, Operand.Constant32_1);
		context.AppendInstruction(subtract ? sub : add, result, sum, doubled);
		BaseTransform unsignedRule = wide
			? subtract ? Unsigned64AAPlusBBMinus2AB.Instance : Unsigned64AAPlusBBPlus2AB.Instance
			: subtract ? Unsigned32AAPlusBBMinus2AB.Instance : Unsigned32AAPlusBBPlus2AB.Instance;
		BaseTransform signedRule = wide
			? subtract ? Unsigned64AAPlusBBMinus2ABSignedCrossTerm.Instance : Unsigned64AAPlusBBPlus2ABSignedCrossTerm.Instance
			: subtract ? Unsigned32AAPlusBBMinus2ABSignedCrossTerm.Instance : Unsigned32AAPlusBBPlus2ABSignedCrossTerm.Instance;
		var transform = new Transform();
		typeof(Transform).GetProperty(nameof(Transform.VirtualRegisters)).SetValue(transform, registers);

		Assert.Equal(!signedCrossTerm, unsignedRule.Match(context, transform));
		Assert.Equal(signedCrossTerm, signedRule.Match(context, transform));
		(signedCrossTerm ? signedRule : unsignedRule).Transform(context, transform);
		Assert.Same(multiply, context.Instruction);
		Assert.Same(result, context.Result);
		foreach (var operand in new[] { context.Operand1, context.Operand2 })
		{
			var definition = Assert.Single(operand.Definitions);
			Assert.Same(subtract ? sub : add, definition.Instruction);
			Assert.Same(a, definition.Operand1);
			Assert.Same(b, definition.Operand2);
		}
	}

	[Theory]
	[InlineData(false, 0, false)]
	[InlineData(false, 0, true)]
	[InlineData(false, 1, false)]
	[InlineData(false, 1, true)]
	[InlineData(false, 2, false)]
	[InlineData(false, 2, true)]
	[InlineData(true, 0, false)]
	[InlineData(true, 0, true)]
	[InlineData(true, 1, false)]
	[InlineData(true, 1, true)]
	[InlineData(true, 2, false)]
	[InlineData(true, 2, true)]
	public void BitwiseOperationsWithAllOnesUseExistingRules(bool wide, int operation, bool reversed)
	{
		var registers = new VirtualRegisters(!wide);
		var value = wide ? registers.Allocate64() : registers.Allocate32();
		var result = wide ? registers.Allocate64() : registers.Allocate32();
		var allOnes = wide ? Operand.CreateConstant64(ulong.MaxValue) : Operand.CreateConstant32(uint.MaxValue);
		var instructions = wide ? new[] { IR.And64, IR.Or64, IR.Xor64 } : new[] { IR.And32, IR.Or32, IR.Xor32 };
		var replacements = wide ? new[] { IR.Move64, IR.Move64, IR.Not64 } : new[] { IR.Move32, IR.Move32, IR.Not32 };
		BaseTransform[] rules = wide
			? [And64Max.Instance, Or64Max.Instance, Xor64Max.Instance, And64Max_v1.Instance, Or64Max_v1.Instance, Xor64Max_v1.Instance]
			: [And32Max.Instance, Or32Max.Instance, Xor32Max.Instance, And32Max_v1.Instance, Or32Max_v1.Instance, Xor32Max_v1.Instance];
		var ruleIndex = operation + (reversed ? 3 : 0);
		var context = new Context(new BasicBlocks().CreateBlock().AfterFirst);
		context.SetInstruction(instructions[operation], result, reversed ? allOnes : value, reversed ? value : allOnes);
		var rule = rules[ruleIndex];

		Assert.Contains(rule, Mosa.Compiler.Framework.Transforms.Optimizations.Auto.AutoTransforms.List);
		Assert.True(rule.Match(context, null));
		rule.Transform(context, null);
		Assert.Same(replacements[operation], context.Instruction);
		Assert.Same(result, context.Result);
		Assert.Equal(operation == 1 ? allOnes.ConstantUnsigned64 : value.ConstantUnsigned64, context.Operand1.ConstantUnsigned64);
		if (operation != 1)
			Assert.Same(value, context.Operand1);
	}

	[Theory]
	[InlineData(false, false)]
	[InlineData(false, true)]
	[InlineData(true, false)]
	[InlineData(true, true)]
	public void UnsignedMultiplyByAllOnesBecomesNegation(bool wide, bool reversed)
	{
		var registers = new VirtualRegisters(!wide);
		var value = wide ? registers.Allocate64() : registers.Allocate32();
		var result = wide ? registers.Allocate64() : registers.Allocate32();
		var allOnes = wide ? Operand.CreateConstant64(ulong.MaxValue) : Operand.CreateConstant32(uint.MaxValue);
		var context = new Context(new BasicBlocks().CreateBlock().AfterFirst);
		var multiply = wide ? IR.MulUnsigned64 : IR.MulUnsigned32;
		var negate = wide ? IR.Neg64 : IR.Neg32;
		BaseTransform[] rules = wide
			? [MulUnsigned64ByNegative1.Instance, MulUnsigned64ByNegative1_v1.Instance]
			: [MulUnsigned32ByNegative1.Instance, MulUnsigned32ByNegative1_v1.Instance];
		context.SetInstruction(multiply, result, reversed ? allOnes : value, reversed ? value : allOnes);

		Assert.Contains(rules[0], Mosa.Compiler.Framework.Transforms.Optimizations.Auto.AutoTransforms.List);
		Assert.Equal(70, rules[0].Priority);
		Assert.Equal(!reversed, rules[0].Match(context, null));
		Assert.Equal(reversed, rules[1].Match(context, null));
		var rule = rules[reversed ? 1 : 0];
		rule.Transform(context, null);
		Assert.Same(negate, context.Instruction);
		Assert.Same(result, context.Result);
		Assert.Same(value, context.Operand1);

		foreach (var excluded in new[] { wide ? Operand.Constant64_0 : Operand.Constant32_0, wide ? Operand.Constant64_1 : Operand.Constant32_1 })
		{
			var excludedContext = new Context(new BasicBlocks().CreateBlock().AfterFirst);
			excludedContext.SetInstruction(multiply, result, reversed ? allOnes : excluded, reversed ? excluded : allOnes);
			Assert.False(rule.Match(excludedContext, null));
		}
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void TruncateAfterExtendReturnsOriginalInt32(bool signExtend)
	{
		var registers = new VirtualRegisters(false);
		var value = registers.Allocate32();
		var extended = registers.Allocate64();
		var result = registers.Allocate32();
		var context = new Context(new BasicBlocks().CreateBlock().AfterFirst);
		var extension = signExtend ? IR.SignExtend32x64 : IR.ZeroExtend32x64;
		context.SetInstruction(extension, extended, value);
		context.AppendInstruction(IR.Truncate64x32, result, extended);
		BaseTransform rule = signExtend ? Truncate64x32FromSignExtend32x64.Instance : Truncate64x32FromZeroExtend32x64.Instance;

		Assert.Contains(rule, Mosa.Compiler.Framework.Transforms.Optimizations.Auto.AutoTransforms.List);
		Assert.True(rule.Match(context, null));
		rule.Transform(context, null);
		Assert.Same(IR.Move32, context.Instruction);
		Assert.Same(result, context.Result);
		Assert.Same(value, context.Operand1);

		var constantExtension = new Context(new BasicBlocks().CreateBlock().AfterFirst);
		var constantResult = registers.Allocate32();
		constantExtension.SetInstruction(extension, extended, Operand.Constant32_7);
		constantExtension.AppendInstruction(IR.Truncate64x32, constantResult, extended);
		Assert.False(rule.Match(constantExtension, null));
	}

	[Theory]
	[InlineData(false, false)]
	[InlineData(false, true)]
	[InlineData(true, false)]
	[InlineData(true, true)]
	public void MultiplicationByNegativeOneUsesStrengthReductionPriority(bool wide, bool reversed)
	{
		var registers = new VirtualRegisters(!wide);
		var value = wide ? registers.Allocate64() : registers.Allocate32();
		var result = wide ? registers.Allocate64() : registers.Allocate32();
		var negativeOne = wide ? Operand.CreateConstant64(ulong.MaxValue) : Operand.CreateConstant32(uint.MaxValue);
		var context = new Context(new BasicBlocks().CreateBlock().AfterFirst);
		context.SetInstruction(wide ? IR.MulSigned64 : IR.MulSigned32, result, reversed ? negativeOne : value, reversed ? value : negativeOne);
		BaseTransform rule = wide
			? reversed ? MulSigned64ByNegative1_v1.Instance : MulSigned64ByNegative1.Instance
			: reversed ? MulSigned32ByNegative1_v1.Instance : MulSigned32ByNegative1.Instance;

		Assert.Equal(70, rule.Priority);
		Assert.Single(Mosa.Compiler.Framework.Transforms.Optimizations.Auto.AutoTransforms.List, item => item == rule);
		Assert.True(rule.Match(context, null));
		if (reversed)
			context.Operand1 = wide ? Operand.Constant64_1 : Operand.Constant32_1;
		else
			context.Operand2 = wide ? Operand.Constant64_1 : Operand.Constant32_1;

		Assert.False(rule.Match(context, null));
		if (reversed)
			context.Operand1 = negativeOne;
		else
			context.Operand2 = negativeOne;

		rule.Transform(context, null);
		Assert.Same(wide ? IR.Neg64 : IR.Neg32, context.Instruction);
		Assert.Same(result, context.Result);
		Assert.Same(value, context.Operand1);
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void SubtractFromZeroBecomesNegation(bool wide)
	{
		var registers = new VirtualRegisters(!wide);
		var value = wide ? registers.Allocate64() : registers.Allocate32();
		var result = wide ? registers.Allocate64() : registers.Allocate32();
		var zero = wide ? Operand.Constant64_0 : Operand.Constant32_0;
		var one = wide ? Operand.Constant64_1 : Operand.Constant32_1;
		var context = new Context(new BasicBlocks().CreateBlock().AfterFirst);
		BaseTransform rule = wide ? Simplification.Sub64FromZero.Instance : Simplification.Sub32FromZero.Instance;
		context.SetInstruction(wide ? IR.Sub64 : IR.Sub32, result, one, value);

		Assert.Contains(rule, Mosa.Compiler.Framework.Transforms.Optimizations.Auto.AutoTransforms.List);
		Assert.False(rule.Match(context, null));
		context.Operand1 = value;
		context.Operand2 = zero;
		Assert.False(rule.Match(context, null));
		context.Operand1 = zero;
		context.Operand2 = value;
		Assert.True(rule.Match(context, null));
		rule.Transform(context, null);
		Assert.Same(wide ? IR.Neg64 : IR.Neg32, context.Instruction);
		Assert.Same(result, context.Result);
		Assert.Same(value, context.Operand1);
	}

	[Theory]
	[InlineData(false, false)]
	[InlineData(false, true)]
	[InlineData(true, false)]
	[InlineData(true, true)]
	public void SignedMultiplySimplificationMatchesNegativeOneAtEitherWidth(bool wide, bool reversed)
	{
		var registers = new VirtualRegisters(!wide);
		var value = wide ? registers.Allocate64() : registers.Allocate32();
		var result = wide ? registers.Allocate64() : registers.Allocate32();
		var negativeOne = wide ? Operand.CreateConstant64(ulong.MaxValue) : Operand.CreateConstant32(uint.MaxValue);
		var context = new Context(new BasicBlocks().CreateBlock().AfterFirst);
		BaseTransform rule = wide
			? reversed ? Simplification.MulSigned64ByNegative1_v1.Instance : Simplification.MulSigned64ByNegative1.Instance
			: reversed ? Simplification.MulSigned32ByNegative1_v1.Instance : Simplification.MulSigned32ByNegative1.Instance;
		context.SetInstruction(wide ? IR.MulSigned64 : IR.MulSigned32, result, reversed ? negativeOne : value, reversed ? value : negativeOne);

		Assert.True(rule.Match(context, null));
		if (reversed)
			context.Operand1 = wide ? Operand.Constant64_1 : Operand.Constant32_1;
		else
			context.Operand2 = wide ? Operand.Constant64_1 : Operand.Constant32_1;

		Assert.False(rule.Match(context, null));
		if (reversed)
			context.Operand1 = negativeOne;
		else
			context.Operand2 = negativeOne;

		rule.Transform(context, null);
		Assert.Same(wide ? IR.Sub64 : IR.Sub32, context.Instruction);
		Assert.Same(result, context.Result);
		Assert.Equal(0ul, context.Operand1.ConstantUnsigned64);
		Assert.Same(value, context.Operand2);
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void SignedRemainderByNegativeOneRequiresAProvablyNonnegativeDividend(bool wide)
	{
		var registers = new VirtualRegisters(!wide);
		var value = wide ? registers.Allocate64() : registers.Allocate32();
		var result = wide ? registers.Allocate64() : registers.Allocate32();
		var negativeOne = wide ? Operand.CreateConstant64(ulong.MaxValue) : Operand.CreateConstant32(uint.MaxValue);
		var minimum = wide ? Operand.CreateConstant64(0x8000000000000000ul) : Operand.CreateConstant32(0x80000000u);
		var context = new Context(new BasicBlocks().CreateBlock().AfterFirst);
		BaseTransform rule = wide ? RemSigned64ByNegative1.Instance : RemSigned32ByNegative1.Instance;
		context.SetInstruction(wide ? IR.RemSigned64 : IR.RemSigned32, result, value, negativeOne);

		Assert.False(rule.Match(context, null));
		context.Operand1 = minimum;
		Assert.False(rule.Match(context, null));
		context.Operand1 = value;
		value.BitValue.NarrowClearBits(wide ? 0x8000000000000000ul : 0x80000000ul);
		context.Operand2 = wide ? Operand.Constant64_1 : Operand.Constant32_1;
		Assert.False(rule.Match(context, null));
		context.Operand2 = negativeOne;
		Assert.True(rule.Match(context, null));
		rule.Transform(context, null);
		Assert.Same(wide ? IR.Move64 : IR.Move32, context.Instruction);
		Assert.Same(result, context.Result);
		Assert.Equal(0ul, context.Operand1.ConstantUnsigned64);
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void SignedRemainderConstantFoldingPreservesOverflowAndZeroDivisor(bool wide)
	{
		var registers = new VirtualRegisters(!wide);
		var result = wide ? registers.Allocate64() : registers.Allocate32();
		var minimum = wide ? Operand.CreateConstant64(0x8000000000000000ul) : Operand.CreateConstant32(0x80000000u);
		var negativeOne = wide ? Operand.CreateConstant64(ulong.MaxValue) : Operand.CreateConstant32(uint.MaxValue);
		var context = new Context(new BasicBlocks().CreateBlock().AfterFirst);
		BaseTransform rule = wide ? ConstantFolding.RemSigned64.Instance : ConstantFolding.RemSigned32.Instance;
		context.SetInstruction(wide ? IR.RemSigned64 : IR.RemSigned32, result, minimum, negativeOne);

		Assert.False(rule.Match(context, null));
		context.Operand2 = wide ? Operand.Constant64_0 : Operand.Constant32_0;
		Assert.False(rule.Match(context, null));
		context.Operand1 = wide ? Operand.Constant64_1 : Operand.Constant32_1;
		context.Operand2 = negativeOne;
		Assert.True(rule.Match(context, null));
		rule.Transform(context, null);
		Assert.Same(wide ? IR.Move64 : IR.Move32, context.Instruction);
		Assert.Equal(0ul, context.Operand1.ConstantUnsigned64);
	}
}
