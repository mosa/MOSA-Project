// Copyright (c) MOSA Project. Licensed under the New BSD License.

namespace Mosa.Runtime.Metadata;

/// <summary>
/// Read-only native-word access used by metadata parsers.
/// </summary>
internal interface IExceptionFuncletTableWords
{
	uint Length { get; }
	uint Read(uint index);
}

/// <summary>
/// Shared validation for the word-oriented exception funclet table format.
/// </summary>
internal static class ExceptionFuncletTableParser
{
	public static bool Contains<TWords>(TWords words, uint wordSize, uint clauseIndex, uint addressOffset)
		where TWords : struct, IExceptionFuncletTableWords
	{
		if ((wordSize != 4 && wordSize != 8) || words.Length < 2)
			return false;

		var tableSize = words.Read(0);
		if (tableSize < wordSize * 2 || tableSize != (ulong)words.Length * wordSize || (tableSize % wordSize) != 0)
			return false;

		var clauseCount = words.Read(1);
		var offset = 2u;
		var found = false;

		for (var clause = 0u; clause < clauseCount; clause++)
		{
			if (!CanRead(offset, 2, words.Length))
				return false;

			var currentClause = words.Read(offset);
			var rangeCount = words.Read(offset + 1);
			offset += 2;

			if (rangeCount > (words.Length - offset) / 2)
				return false;

			for (var range = 0u; range < rangeCount; range++)
			{
				var start = words.Read(offset);
				var end = words.Read(offset + 1);
				offset += 2;

				if (end < start)
					return false;

				if (currentClause == clauseIndex && addressOffset >= start && addressOffset < end)
					found = true;
			}
		}

		return offset == words.Length && found;
	}

	private static bool CanRead(uint offset, uint size, uint wordCount)
	{
		return offset <= wordCount && size <= wordCount - offset;
	}
}
