// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Reflection;
using System.Runtime.CompilerServices;
using Mosa.Compiler.Framework.Linker;
using Mosa.Utility.Configuration;
using Mosa.Utility.SourceCodeGenerator;
using Xunit;

namespace Mosa.Compiler.Framework.xUnit;

public class OpcodeAppendCombinerTests
{
	private sealed class TestInstructionBuilder : BuildInstructionFiles
	{
		public TestInstructionBuilder() : base(null, null, "Mosa.Compiler.x64", null) { }

		public string Text => Lines.ToString();
	}

	private static string Lines(params string[] lines) => string.Join(Environment.NewLine, lines) + Environment.NewLine;

	[Fact]
	public void EmitBitsRunsCombinerWithoutGeneratingFiles()
	{
		var builder = new TestInstructionBuilder();
		var emitBits = typeof(BuildInstructionFiles).GetMethod("EmitBits", BindingFlags.Instance | BindingFlags.NonPublic);

		emitBits.Invoke(builder, new object[] { "0x0F|0xA2|reg3:o1", 0 });

		Assert.Equal(Lines("\t\topcodeEncoder.Append16Bits(0x0FA2);", "\t\topcodeEncoder.Append3Bits(node.Operand1.Register.RegisterCode);"), builder.Text);
	}

	[Fact]
	public void CombinesOnlyAdjacentLiteralAppends()
	{
		var input = Lines(
			"\t\topcodeEncoder.Append8Bits(0xC4);",
			"\t\topcodeEncoder.Append1Bit(0b1);",
			"\t\topcodeEncoder.Append1Bit(0b1);",
			"\t\topcodeEncoder.Append1BitNot(node.Operand1.Register.RegisterCode >> 3);",
			"\t\topcodeEncoder.Append4Bits(0b0001);",
			"\t\topcodeEncoder.Append1Bit(0b0);",
			"\t\topcodeEncoder.Append1Bit(0b0);",
			"\t\topcodeEncoder.Append4BitsNot(node.Result.Register.RegisterCode);",
			"\t\topcodeEncoder.Append8Bits(0x0F);",
			"\t\topcodeEncoder.Append8Bits(0xA2);");
		var expected = Lines(
			"\t\topcodeEncoder.Append8Bits(0xC4);",
			"\t\topcodeEncoder.Append2Bits(0b11);",
			"\t\topcodeEncoder.Append1BitNot(node.Operand1.Register.RegisterCode >> 3);",
			"\t\topcodeEncoder.Append6Bits(0b000100);",
			"\t\topcodeEncoder.Append4BitsNot(node.Result.Register.RegisterCode);",
			"\t\topcodeEncoder.Append16Bits(0x0FA2);");

		Assert.Equal(expected, OpcodeAppendCombiner.Combine(input));
	}

	[Fact]
	public void PreservesBoundariesAndUnsupportedWidths()
	{
		var input = Lines(
			"\t\topcodeEncoder.Append8Bits(0xAA);",
			"\t\topcodeEncoder.SuppressByte(0x40);",
			"\t\topcodeEncoder.Append8Bits(node.Operand1.Register.RegisterCode);",
			"\t\topcodeEncoder.AppendInteger8(0x12);",
			"\t\topcodeEncoder.Append8Bits(0x01);",
			"\t\topcodeEncoder.Append1Bit(0b1);",
			"\t\topcodeEncoder.Append8Bits(0xFF);",
			"\t\topcodeEncoder.Append32Bits(0xFFFFFFFF);");

		Assert.Equal(input, OpcodeAppendCombiner.Combine(input));
	}

	[Fact]
	public void CombinesUpTo32BitsAndKeepsLeadingZeros()
	{
		var input = Lines(
			"\topcodeEncoder.Append8Bits(0x00);",
			"\topcodeEncoder.Append8Bits(0x01);",
			"\topcodeEncoder.Append8Bits(0x02);",
			"\topcodeEncoder.Append8Bits(0x03);",
			"\topcodeEncoder.Append8Bits(0x04);",
			"\topcodeEncoder.Append8Bits(0x05);");

		Assert.Equal(Lines("\topcodeEncoder.Append32Bits(0x00010203);", "\topcodeEncoder.Append16Bits(0x0405);"), OpcodeAppendCombiner.Combine(input));
	}

	[Fact]
	public void CombinesThreeBytesInto24Bits()
	{
		var input = Lines("opcodeEncoder.Append8Bits(0x00);", "opcodeEncoder.Append8Bits(0x12);", "opcodeEncoder.Append8Bits(0x34);");

		Assert.Equal(Lines("opcodeEncoder.Append24Bits(0x001234);"), OpcodeAppendCombiner.Combine(input));
	}

	[Theory]
	[InlineData(8)]
	[InlineData(32)]
	public void CombinedAppendsPreserveEncoderBytesAtEveryBitOffset(int encoderSize)
	{
		var input = Lines(
			"opcodeEncoder.Append4Bits(0b0010);",
			"opcodeEncoder.Append1Bit(0b1);",
			"opcodeEncoder.Append1Bit(0b0);",
			"opcodeEncoder.Append8Bits(0xC4);",
			"opcodeEncoder.Append8Bits(0x0F);",
			"opcodeEncoder.Append8Bits(0xA2);",
			"opcodeEncoder.Append4Bits(0xF);");
		var optimized = OpcodeAppendCombiner.Combine(input);

		Assert.NotEqual(input, optimized);

		for (var offset = 0; offset < encoderSize; offset++)
		{
			Assert.Equal(Encode(input, encoderSize, offset), Encode(optimized, encoderSize, offset));
		}
	}

	private static byte[] Encode(string input, int size, int offset)
	{
		var compiler = (Compiler)RuntimeHelpers.GetUninitializedObject(typeof(Compiler));
		var settings = new MosaSettings();
		settings.SetDefaultSettings();
		typeof(Compiler).GetField("<MosaSettings>k__BackingField", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(compiler, settings);
		typeof(Compiler).GetField("<Architecture>k__BackingField", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(compiler, new Mosa.Compiler.x64.Architecture());
		typeof(Compiler).GetField("<LockMonitor>k__BackingField", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(compiler, new LockMonitor(compiler));
		var linker = new MosaLinker(compiler);
		var stream = new MemoryStream();
		var encoder = new OpcodeEncoder(size);
		_ = new CodeEmitter("test", linker, stream, encoder);

		for (var i = 0; i < offset; i++)
		{
			encoder.Append1Bit(i % 2);
		}

		var bitCount = offset;

		foreach (var line in input.Split(Environment.NewLine, StringSplitOptions.RemoveEmptyEntries))
		{
			var start = line.IndexOf("Append", StringComparison.Ordinal) + "Append".Length;
			var end = line.IndexOf('B', start);
			var width = int.Parse(line[start..end]);
			var literalStart = line.IndexOf("0", end, StringComparison.Ordinal);
			var literal = line[literalStart..^2];
			var value = Convert.ToUInt32(literal[2..], literal[1] == 'x' ? 16 : 2);

			switch (width)
			{
				case 1: encoder.Append1Bit(value); break;
				case 2: encoder.Append2Bits(value); break;
				case 3: encoder.Append3Bits(value); break;
				case 4: encoder.Append4Bits(value); break;
				case 5: encoder.Append5Bits(value); break;
				case 6: encoder.Append6Bits(value); break;
				case 7: encoder.Append7Bits(value); break;
				case 8: encoder.Append8Bits((byte)value); break;
				case 12: encoder.Append12Bits(value); break;
				case 14: encoder.Append14Bits(value); break;
				case 16: encoder.Append16Bits(value); break;
				case 24: encoder.Append24Bits(value); break;
				case 32: encoder.Append32Bits(value); break;
				default: throw new InvalidOperationException($"Unsupported width: {width}");
			}

			bitCount += width;
		}

		while (bitCount++ % size != 0)
		{
			encoder.Append1Bit(0);
		}

		return stream.ToArray();
	}
}
