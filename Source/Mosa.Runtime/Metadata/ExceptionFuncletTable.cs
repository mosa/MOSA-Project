// Copyright (c) MOSA Project. Licensed under the New BSD License.

namespace Mosa.Runtime.Metadata;

/// <summary>
/// Native address ranges for exception filter funclets, grouped by IL clause index.
/// </summary>
public struct ExceptionFuncletTable
{
	private Pointer ptr;

	public ExceptionFuncletTable(Pointer ptr) => this.ptr = ptr;

	public bool IsNull => ptr.IsNull;
	public uint Count => ptr.Load32();

	public bool Contains(uint clauseIndex, uint addressOffset)
	{
		var cursor = ptr + Pointer.Size;

		for (var clause = 0u; clause < Count; clause++)
		{
			var currentClause = cursor.Load32();
			var rangeCount = cursor.Load32(Pointer.Size);
			cursor += Pointer.Size * 2;

			for (var range = 0u; range < rangeCount; range++)
			{
				var start = cursor.Load32();
				var end = cursor.Load32(Pointer.Size);
				cursor += Pointer.Size * 2;

				if (currentClause == clauseIndex && addressOffset >= start && addressOffset < end)
					return true;
			}
		}

		return false;
	}
}
