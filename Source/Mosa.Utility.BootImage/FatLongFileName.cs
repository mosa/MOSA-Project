// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Buffers.Binary;

namespace Mosa.Utility.BootImage;

/// <summary>Encodes VFAT long-file-name entries for a supplied 8.3 directory name.</summary>
public static class FatLongFileName
{
	private static readonly int[] CharacterOffsets = [1, 3, 5, 7, 9, 14, 16, 18, 20, 22, 24, 28, 30];

	/// <summary>Returns long-name directory entries in their on-disk order.</summary>
	public static byte[][] Encode(string name, string shortName)
	{
		ArgumentException.ThrowIfNullOrEmpty(name);
		ArgumentException.ThrowIfNullOrEmpty(shortName);
		if (name.Length > 255 || name[^1] is ' ' or '.')
			throw new ArgumentException("The long filename must have at most 255 characters and cannot end in a space or dot.", nameof(name));

		for (var index = 0; index < name.Length; index++)
		{
			var character = name[index];
			if (character < 32 || character is '"' or '*' or '/' or ':' or '<' or '>' or '?' or '\\' or '|' or '\ufffe' or '\uffff')
				throw new ArgumentException("The long filename contains an invalid FAT character.", nameof(name));
			if (char.IsHighSurrogate(character))
			{
				if (++index == name.Length || !char.IsLowSurrogate(name[index]))
					throw new ArgumentException("The long filename contains invalid UTF-16.", nameof(name));
			}
			else if (char.IsLowSurrogate(character))
				throw new ArgumentException("The long filename contains invalid UTF-16.", nameof(name));
		}

		if (shortName.Length != 11 || shortName[0] == ' ')
			throw new ArgumentException("The short filename must be an uppercase, space-padded 8.3 name.", nameof(shortName));

		byte checksum = 0;
		var padding = false;
		for (var index = 0; index < shortName.Length; index++)
		{
			if (index == 8)
				padding = false;

			var character = shortName[index];
			if (character == ' ')
				padding = true;
			else if (padding || !(character is >= 'A' and <= 'Z' or >= '0' and <= '9' or '_' or '-' or '$' or '~'))
				throw new ArgumentException("The short filename must be an uppercase, space-padded 8.3 name.", nameof(shortName));

			checksum = (byte)(((checksum & 1) << 7) + (checksum >> 1) + character);
		}

		var count = (name.Length + 12) / 13;
		var entries = new byte[count][];
		for (var diskIndex = 0; diskIndex < count; diskIndex++)
		{
			var sequence = count - diskIndex;
			var entry = new byte[32];
			entry[0] = (byte)(sequence | (diskIndex == 0 ? 0x40 : 0));
			entry[11] = 0x0f;
			entry[13] = checksum;
			for (var index = 0; index < 13; index++)
			{
				var position = (sequence - 1) * 13 + index;
				var codeUnit = position < name.Length ? name[position] : position == name.Length ? '\0' : '\uffff';
				BinaryPrimitives.WriteUInt16LittleEndian(entry.AsSpan(CharacterOffsets[index], 2), codeUnit);
			}

			entries[diskIndex] = entry;
		}

		return entries;
	}
}
