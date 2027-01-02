// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Buffers.Binary;
using System.Text;

namespace Mosa.Utility.Composer.Compiler;

internal sealed record ElfKernelNotes(bool HasGenerationNote, string Generation, bool HasBuildId, string BuildId)
{
	public static ElfKernelNotes Read(Stream source)
	{
		if (source.CanSeek)
			return ReadSeekable(source);

		using var copy = new MemoryStream();
		source.CopyTo(copy);
		return ReadSeekable(copy);
	}

	private static ElfKernelNotes ReadSeekable(Stream stream)
	{
		var empty = new ElfKernelNotes(false, null, false, null);
		Span<byte> header = stackalloc byte[64];

		if (!ReadAt(stream, 0, header[..16]) || !header[..4].SequenceEqual(new byte[] { 0x7f, (byte)'E', (byte)'L', (byte)'F' }) || header[4] is not (1 or 2) || header[5] is not (1 or 2))
			return empty;

		var is64 = header[4] == 2;
		var little = header[5] == 1;
		var headerLength = is64 ? 64 : 52;

		if (!ReadAt(stream, 0, header[..headerLength]))
			return empty;

		var sectionOffset = is64 ? U64(header[40..], little) : U32(header[32..], little);
		var entrySize = U16(header[(is64 ? 58 : 46)..], little);
		var count = U16(header[(is64 ? 60 : 48)..], little);
		var minimumSize = is64 ? 64 : 40;

		if (entrySize < minimumSize || sectionOffset > (ulong)stream.Length || (ulong)count * entrySize > (ulong)stream.Length - sectionOffset)
			return empty;

		var hasMosa = false;
		string generation = null;
		var hasBuildId = false;
		string buildId = null;
		Span<byte> section = stackalloc byte[64];
		Span<byte> note = stackalloc byte[12];
		Span<byte> owner = stackalloc byte[8];
		Span<byte> text = stackalloc byte[32];

		for (var index = 0; index < count; index++)
		{
			if (!ReadAt(stream, sectionOffset + (ulong)index * entrySize, section[..minimumSize]) || U32(section[4..], little) != 7)
				continue;

			var offset = is64 ? U64(section[24..], little) : U32(section[16..], little);
			var size = is64 ? U64(section[32..], little) : U32(section[20..], little);

			if (offset > (ulong)stream.Length || size > (ulong)stream.Length - offset)
				continue;

			var end = offset + size;
			uint? version = null;
			string name = null;
			var thisMosa = false;

			while (offset <= end && end - offset >= 12 && ReadAt(stream, offset, note))
			{
				var nameSize = U32(note, little);
				var descSize = U32(note[4..], little);
				var type = U32(note[8..], little);
				var paddedName = ((ulong)nameSize + 3) & ~3UL;
				var paddedDesc = ((ulong)descSize + 3) & ~3UL;
				offset += 12;

				if (paddedName > end - offset || paddedDesc > end - offset - paddedName)
					break;

				owner.Clear();
				var recognized = nameSize <= (uint)owner.Length && ReadAt(stream, offset, owner[..(int)nameSize]);
				var descriptor = offset + paddedName;

				if (recognized && nameSize == 5 && owner[..5].SequenceEqual("MOSA\0"u8))
				{
					thisMosa = true;

					if (type == 0 && descSize == 4 && ReadAt(stream, descriptor, note[..4]))
						version = U32(note, little);
					else if (type == 1 && descSize is > 0 and <= 32)
					{
						if (ReadAt(stream, descriptor, text[..(int)descSize]))
							name = Encoding.ASCII.GetString(text[..(int)descSize]).TrimEnd('\0');
					}
				}
				else if (recognized && nameSize == 4 && owner[..4].SequenceEqual("GNU\0"u8) && type == 3)
				{
					hasBuildId = true;

					if (descSize is > 0 and <= 128)
					{
						var bytes = new byte[descSize];

						if (ReadAt(stream, descriptor, bytes))
							buildId = Convert.ToHexStringLower(bytes);
					}
				}

				offset = descriptor + paddedDesc;
			}

			if (thisMosa)
			{
				hasMosa = true;
				generation = version is <= 1 ? name switch
				{
					"Core2" => "base",
					"SandyBridge" => "sandybridge",
					"Haswell" => "modern",
					_ => null
				} : null;
			}
		}

		return new ElfKernelNotes(hasMosa, generation, hasBuildId, buildId);
	}

	private static bool ReadAt(Stream stream, ulong offset, Span<byte> buffer)
	{
		if (offset > (ulong)stream.Length || (ulong)buffer.Length > (ulong)stream.Length - offset)
			return false;

		stream.Position = (long)offset;
		return stream.ReadAtLeast(buffer, buffer.Length, throwOnEndOfStream: false) == buffer.Length;
	}

	private static ushort U16(ReadOnlySpan<byte> bytes, bool little) => little ? BinaryPrimitives.ReadUInt16LittleEndian(bytes) : BinaryPrimitives.ReadUInt16BigEndian(bytes);
	private static uint U32(ReadOnlySpan<byte> bytes, bool little) => little ? BinaryPrimitives.ReadUInt32LittleEndian(bytes) : BinaryPrimitives.ReadUInt32BigEndian(bytes);
	private static ulong U64(ReadOnlySpan<byte> bytes, bool little) => little ? BinaryPrimitives.ReadUInt64LittleEndian(bytes) : BinaryPrimitives.ReadUInt64BigEndian(bytes);
}
