// Copyright (c) MOSA Project. Licensed under the New BSD License.

namespace Mosa.Runtime.Metadata;

public struct ProtectedRegionDefinition
{
	#region layout

	// uint		_startOffset;
	// uint		_endOffset;
	// uint		_handlerOffset;
	// uint		_handlerType;
	// Pointer	_exceptionType;
	// uint		_filterOffset;
	// uint		_tryStartOffset;
	// uint		_tryEndOffset;
	// uint		_clauseIndex;
	// uint		_parentClauseIndex;
	// uint		_funcletParentClauseIndex;

	#endregion layout

	public readonly Pointer Ptr;

	public ProtectedRegionDefinition(Pointer ptr)
	{
		Ptr = ptr;
	}

	public bool IsNull => Ptr.IsNull;

	public uint StartOffset => Ptr.Load32();

	public uint EndOffset => Ptr.Load32(Pointer.Size);

	public uint HandlerOffset => Ptr.Load32(Pointer.Size * 2);

	public ExceptionHandlerType HandlerType => (ExceptionHandlerType)Ptr.Load32(Pointer.Size * 3);

	public TypeDefinition ExceptionType => new TypeDefinition(Ptr.LoadPointer(Pointer.Size * 4));

	public uint FilterOffset => Ptr.Load32(Pointer.Size * 5);

	public uint TryStartOffset => Ptr.Load32(Pointer.Size * 6);

	public uint TryEndOffset => Ptr.Load32(Pointer.Size * 7);

	public uint ClauseIndex => Ptr.Load32(Pointer.Size * 8);

	public uint ParentClauseIndex => Ptr.Load32(Pointer.Size * 9);

	public uint FuncletParentClauseIndex => Ptr.Load32(Pointer.Size * 10);
}
