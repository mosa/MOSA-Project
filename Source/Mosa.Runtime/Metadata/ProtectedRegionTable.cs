// Copyright (c) MOSA Project. Licensed under the New BSD License.

namespace Mosa.Runtime.Metadata;

/// <summary>
/// Protected Region Table
/// </summary>
public struct ProtectedRegionTable
{
	#region layout

	// uint			_numberOfRegions;
	// uint			_numberOfClauses;
	// Pointer[]	_protectedRegionDefinitions

	#endregion layout

	public Pointer Ptr;

	public ProtectedRegionTable(Pointer ptr)
	{
		Ptr = ptr;
	}

	public bool IsNull => Ptr.IsNull;

	public uint NumberOfRegions => Ptr.Load32();
	public uint NumberOfClauses => Ptr.Load32(Pointer.Size);

	public ProtectedRegionDefinition GetProtectedRegionDefinition(uint slot)
	{
		return new ProtectedRegionDefinition(Ptr.LoadPointer(Pointer.Size * 2 + Pointer.Size * (int)slot));
	}
}
