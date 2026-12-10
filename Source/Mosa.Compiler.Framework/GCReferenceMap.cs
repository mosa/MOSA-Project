// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.MosaTypeSystem;

namespace Mosa.Compiler.Framework;

/// <summary>
/// Locates the GC references held in a stack slot.
/// </summary>
public static class GCReferenceMap
{
	private const int MaxValueTypeDepth = 16;

	/// <summary>
	/// Returns the byte offsets (relative to the start of the slot) of every GC reference held by the slot.
	/// </summary>
	public static List<(int Offset, bool IsObject)> GetReferenceWords(Operand operand, MosaTypeLayout typeLayout)
	{
		var words = new List<(int Offset, bool IsObject)>();

		if (operand.IsObject)
			words.Add((0, true));
		else if (operand.IsManagedPointer)
			words.Add((0, false));
		else if (operand.IsValueType && operand.Type != null)
			AddValueTypeReferences(operand.Type, 0, words, 0, typeLayout);

		return words;
	}

	/// <summary>
	/// Returns the byte offsets (relative to the start of the value) of every GC reference held by a value of the given type.
	/// </summary>
	public static List<(int Offset, bool IsObject)> GetReferenceWords(MosaType type, MosaTypeLayout typeLayout)
	{
		var words = new List<(int Offset, bool IsObject)>();

		if (type == null)
			return words;

		if (type.IsReferenceType)
			words.Add((0, true));
		else if (type.IsManagedPointer)
			words.Add((0, false));
		else if (type.IsUserValueType)
			AddValueTypeReferences(type, 0, words, 0, typeLayout);

		return words;
	}

	private static void AddValueTypeReferences(MosaType type, int baseOffset, List<(int Offset, bool IsObject)> words, int depth, MosaTypeLayout typeLayout)
	{
		if (depth > MaxValueTypeDepth || !type.IsUserValueType)
			return;

		foreach (var field in type.Fields)
		{
			if (field.IsStatic || field.FieldType == null)
				continue;

			var offset = baseOffset + (int)typeLayout.GetFieldOffset(field);

			if (field.FieldType.IsReferenceType)
				words.Add((offset, true));
			else if (field.FieldType.IsManagedPointer)
				words.Add((offset, false));
			else if (field.FieldType.IsUserValueType)
				AddValueTypeReferences(field.FieldType, offset, words, depth + 1, typeLayout);
		}
	}
}