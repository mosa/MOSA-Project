// Copyright (c) MOSA Project. Licensed under the New BSD License.

namespace Mosa.Runtime.Metadata;

public struct MethodDefinition
{
	#region layout

	// Pointer		_name;
	// Pointer		_customAttributes;
	// uint			_attributes;
	// uint			_stackSize;
	// Pointer		_method;
	// Pointer		_returnType;
	// Pointer		_protectedRegionTable;
	// Pointer		_gcTrackingInformation;
	// uint			_numberOfParameters;
	// int			_exceptionDispatchContextOffset;
	// int			_exceptionDispatchObjectOffset;
	// Pointer[]	_parameterDefinitions;
	// Pointer		_exceptionFuncletTable;
	#endregion layout

	public Pointer Ptr;

	public MethodDefinition(Pointer ptr)
	{
		Ptr = ptr;
	}

	public bool IsNull => Ptr.IsNull;

	public string Name => (string)Intrinsic.GetObjectFromAddress(Ptr.LoadPointer());

	public uint StackSize => Ptr.Load16(Pointer.Size * 3);

	public Pointer Method => Ptr.LoadPointer(Pointer.Size * 4);

	public ProtectedRegionTable ProtectedRegionTable => new ProtectedRegionTable(Ptr.LoadPointer(Pointer.Size * 6));

	public int ExceptionDispatchContextOffset => (int)Ptr.Load32(Pointer.Size * 9);

	public int ExceptionDispatchObjectOffset => (int)Ptr.Load32(Pointer.Size * 10);

	public uint NumberOfParameters => Ptr.Load32(Pointer.Size * 8);

	public Pointer ExceptionFuncletTable => Ptr.LoadPointer(Pointer.Size * (11 + (int)NumberOfParameters));
}
