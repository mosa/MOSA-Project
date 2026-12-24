// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Text;
using System.Text.RegularExpressions;

namespace Mosa.Utility.SourceCodeGenerator;

internal static class OpcodeAppendCombiner
{
	private static readonly Regex LiteralAppend = new(
		@"^(\t*)opcodeEncoder\.Append(1Bit|2Bits|3Bits|4Bits|5Bits|6Bits|7Bits|8Bits|12Bits|14Bits|16Bits|24Bits|32Bits|Short)\((0x[0-9a-fA-F]{1,8}|0b[01]{1,32})\);$",
		RegexOptions.CultureInvariant);

	internal static string Combine(string emitted)
	{
		var lines = new List<string>();
		using var reader = new StringReader(emitted);
		string line;

		while ((line = reader.ReadLine()) != null)
		{
			lines.Add(line);
		}

		var output = new StringBuilder();

		for (var index = 0; index < lines.Count;)
		{
			if (!TryParse(lines[index], out var indent, out _, out _))
			{
				output.AppendLine(lines[index++]);
				continue;
			}

			var width = 0;
			var value = 0UL;
			var bestEnd = index;
			var bestWidth = 0;
			var bestValue = 0UL;

			for (var next = index; next < lines.Count; next++)
			{
				if (!TryParse(lines[next], out var nextIndent, out var nextWidth, out var nextValue)
					|| nextIndent != indent || width + nextWidth > 32)
					break;

				value = (value << nextWidth) | nextValue;
				width += nextWidth;

				if (next > index && IsSupportedWidth(width))
				{
					bestEnd = next;
					bestWidth = width;
					bestValue = value;
				}
			}

			if (bestWidth == 0)
			{
				output.AppendLine(lines[index++]);
				continue;
			}

			var method = bestWidth == 1 ? "Append1Bit" : $"Append{bestWidth}Bits";
			var literal = bestWidth % 4 == 0
				? $"0x{bestValue.ToString($"X{bestWidth / 4}")}"
				: "0b" + Convert.ToString((long)bestValue, 2).PadLeft(bestWidth, '0');

			output.AppendLine($"{indent}opcodeEncoder.{method}({literal});");
			index = bestEnd + 1;
		}

		return output.ToString();
	}

	private static bool TryParse(string line, out string indent, out int width, out uint value)
	{
		indent = null;
		width = 0;
		value = 0;
		var match = LiteralAppend.Match(line);

		if (!match.Success)
			return false;

		indent = match.Groups[1].Value;
		var method = match.Groups[2].Value;
		width = method == "Short" ? 16 : int.Parse(method[..method.IndexOf('B')]);
		var literal = match.Groups[3].Value;
		value = Convert.ToUInt32(literal[2..], literal[1] == 'x' ? 16 : 2);

		if (width < 32)
		{
			value &= (1u << width) - 1;
		}

		return true;
	}

	private static bool IsSupportedWidth(int width)
	{
		return width is >= 1 and <= 8 or 12 or 14 or 16 or 24 or 32;
	}
}
