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

	public bool Contains(uint clauseIndex, uint addressOffset)
	{
		if (ptr.IsNull)
			return false;

		var pointerSize = (uint)Pointer.Size;
		var tableSize = ptr.Load32();
		if (tableSize < pointerSize * 2 || (tableSize % pointerSize) != 0)
			return false;

		var words = new PointerWords(ptr, tableSize / pointerSize);
		return ExceptionFuncletTableParser.Contains(words, pointerSize, clauseIndex, addressOffset);
	}

	private readonly struct PointerWords : IExceptionFuncletTableWords
	{
		private readonly Pointer ptr;

		public PointerWords(Pointer ptr, uint length)
		{
			this.ptr = ptr;
			Length = length;
		}

		public uint Length { get; }

		public uint Read(uint index) => ptr.Load32(index * (uint)Pointer.Size);
	}
}
