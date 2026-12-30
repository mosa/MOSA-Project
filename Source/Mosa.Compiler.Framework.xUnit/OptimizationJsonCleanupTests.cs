// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Text.Json;
using Mosa.Compiler.Framework.Transforms.Optimizations.Auto.Algebraic;
using Mosa.Compiler.Framework.Transforms.Optimizations.Auto.StrengthReduction;
using Xunit;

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
	[InlineData(false)]
	[InlineData(true)]
	public void MultiplicationByNegativeOneUsesStrengthReductionPriority(bool wide)
	{
		var registers = new VirtualRegisters(!wide);
		var value = wide ? registers.Allocate64() : registers.Allocate32();
		var result = wide ? registers.Allocate64() : registers.Allocate32();
		var negativeOne = wide ? Operand.CreateConstant64(ulong.MaxValue) : Operand.CreateConstant32(uint.MaxValue);
		var context = new Context(new BasicBlocks().CreateBlock().AfterFirst);
		context.SetInstruction(wide ? IR.MulSigned64 : IR.MulSigned32, result, value, negativeOne);
		BaseTransform rule = wide ? MulSigned64ByNegative1.Instance : MulSigned32ByNegative1.Instance;

		Assert.Equal(70, rule.Priority);
		Assert.True(rule.Match(context, null));
		context.Operand2 = wide ? Operand.Constant64_1 : Operand.Constant32_1;
		Assert.False(rule.Match(context, null));
		context.Operand2 = negativeOne;
		rule.Transform(context, null);
		Assert.Same(wide ? IR.Neg64 : IR.Neg32, context.Instruction);
		Assert.Same(result, context.Result);
		Assert.Same(value, context.Operand1);
	}
}
