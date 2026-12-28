// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Threading;
using Mosa.Runtime.Metadata;

namespace Mosa.Runtime;

public static class Internal
{
	#region Data Members

	internal static int objectSequence;

	/// <summary>
	/// An object header the following memory layout:
	///   - Hash Value (32-bit)
	///   - Lock and Status (32-bit)
	///   - MethodTable (native int)
	/// </summary>
	internal static int ObjectHeaderSize
	{
		[MethodImpl(MethodImplOptions.AggressiveInlining)]
		get => 4 + 4 + Pointer.Size;
	}

	#endregion Data Members

	#region Allocation

	[MethodImpl(MethodImplOptions.NoInlining)]
	public static Pointer AllocateObject(Pointer methodTable, uint classSize)
	{
		if (classSize > uint.MaxValue - (uint)ObjectHeaderSize)
			ThrowOverflowException();

		var hashvalue = Interlocked.Increment(ref objectSequence);

		// An object has the following memory layout:
		//   - Object Header
		//   - 0 .. n object data fields
		//
		// Object references point to the end of the header
		// so accessing the header requires negative offsets from the object reference

		var allocationSize = (uint)ObjectHeaderSize + classSize;

		var memory = GC.AllocateObject(allocationSize);

		// Hash
		memory.Store32(0, hashvalue);

		// Lock & Status
		memory.Store32(4, 0);

		// Set MethodTable
		memory.StorePointer(8, methodTable);

		return memory + ObjectHeaderSize;
	}

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public static Pointer AllocateObject(Pointer methodTable, int classSize)
	{
		return AllocateObject(methodTable, (uint)classSize);
	}

	[MethodImpl(MethodImplOptions.NoInlining)]
	public static Pointer AllocateArray(Pointer methodTable, uint elementSize, uint elements)
	{
		// An array has the following memory layout:
		//   - Object Header
		//   - Length (native int)
		//   - ElementType[length] elements
		//
		// Object references point to the end of the header
		// so accessing the header requires negative offsets from the object reference

		var payloadSize = (ulong)Pointer.Size + (ulong)elements * elementSize;
		if (payloadSize > uint.MaxValue)
			ThrowOverflowException();

		var memory = AllocateObject(methodTable, (uint)payloadSize);

		if (Pointer.Size == 4)
		{
			memory.Store32(0, elements);
		}
		else
		{
			memory.Store64(0u, elements);
		}

		return memory;
	}

	[MethodImpl(MethodImplOptions.NoInlining)]
	public static Pointer AllocateString(Pointer methodTable, uint length)
	{
		return AllocateArray(methodTable, sizeof(char), length);
	}

	#endregion Allocation

	#region (Un)Boxing

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public static Pointer Box8(Pointer methodTable, byte value)
	{
		var memory = AllocateObject(methodTable, 1);

		memory.Store8(value);

		return memory;
	}

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public static Pointer Box16(Pointer methodTable, ushort value)
	{
		var memory = AllocateObject(methodTable, 4);

		memory.Store16(value);

		return memory;
	}

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public static Pointer Box32(Pointer methodTable, uint value)
	{
		var memory = AllocateObject(methodTable, 4);

		memory.Store32(value);

		return memory;
	}

	[MethodImpl(MethodImplOptions.NoInlining)]
	public static Pointer Box64(Pointer methodTable, ulong value)
	{
		var memory = AllocateObject(methodTable, 8);

		memory.Store64(0, value);

		return memory;
	}

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public static Pointer BoxR4(Pointer methodTable, float value)
	{
		var memory = AllocateObject(methodTable, 4);

		memory.StoreR4(value);

		return memory;
	}

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public static Pointer BoxR8(Pointer methodTable, double value)
	{
		var memory = AllocateObject(methodTable, 8);

		memory.StoreR8(value);

		return memory;
	}

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public static Pointer Box(Pointer methodTable, Pointer value, uint size)
	{
		var memory = AllocateObject(methodTable, size);

		MemoryCopy(memory, value, size);

		return memory;
	}

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public static Pointer UnboxAny(Pointer src, Pointer dest, uint size)
	{
		// TODO: Check if compatible type

		MemoryCopy(dest, src, size);

		return dest;
	}

	#endregion (Un)Boxing

	#region Memory Manipulation

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public static void MemorySet_4(Pointer dest, byte value)
	{
		dest.Store32(0, value * 0x01010101u);
	}

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public static void MemorySet_8(Pointer dest, byte value)
	{
		var word = value * 0x0101010101010101UL;
		dest.Store64(0, word);
	}

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public static void MemorySet_12(Pointer dest, byte value)
	{
		var word = value * 0x0101010101010101UL;
		dest.Store64(0, word);
		dest.Store64(4, word);
	}

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public static void MemorySet_16(Pointer dest, byte value)
	{
		var word = value * 0x0101010101010101UL;
		dest.Store64(0, word);
		dest.Store64(8, word);
	}

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public static void MemorySet_24(Pointer dest, byte value)
	{
		var word = value * 0x0101010101010101UL;
		dest.Store64(0, word);
		dest.Store64(8, word);
		dest.Store64(16, word);
	}

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public static void MemorySet_32(Pointer dest, byte value)
	{
		var word = value * 0x0101010101010101UL;
		dest.Store64(0, word);
		dest.Store64(8, word);
		dest.Store64(16, word);
		dest.Store64(24, word);
	}

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public static void MemorySet_48(Pointer dest, byte value)
	{
		var word = value * 0x0101010101010101UL;
		dest.Store64(0, word);
		dest.Store64(8, word);
		dest.Store64(16, word);
		dest.Store64(24, word);
		dest.Store64(32, word);
		dest.Store64(40, word);
	}

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public static void MemorySet_64(Pointer dest, byte value)
	{
		var word = value * 0x0101010101010101UL;
		dest.Store64(0, word);
		dest.Store64(8, word);
		dest.Store64(16, word);
		dest.Store64(24, word);
		dest.Store64(32, word);
		dest.Store64(40, word);
		dest.Store64(48, word);
		dest.Store64(56, word);
	}

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public static void MemoryCopy_4(Pointer dest, Pointer src)
	{
		dest.Store32(0, src.Load32(0));
	}

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public static void MemoryCopy_8(Pointer dest, Pointer src)
	{
		dest.Store64(0, src.Load64(0));
	}

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public static void MemoryCopy_12(Pointer dest, Pointer src)
	{
		dest.Store64(0, src.Load64(0));
		dest.Store64(4, src.Load64(4));
	}

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public static void MemoryCopy_16(Pointer dest, Pointer src)
	{
		dest.Store64(0, src.Load64(0));
		dest.Store64(8, src.Load64(8));
	}

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public static void MemoryCopy_24(Pointer dest, Pointer src)
	{
		dest.Store64(0, src.Load64(0));
		dest.Store64(8, src.Load64(8));
		dest.Store64(16, src.Load64(16));
	}

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public static void MemoryCopy_32(Pointer dest, Pointer src)
	{
		dest.Store64(0, src.Load64(0));
		dest.Store64(8, src.Load64(8));
		dest.Store64(16, src.Load64(16));
		dest.Store64(24, src.Load64(24));
	}

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public static void MemoryCopy_48(Pointer dest, Pointer src)
	{
		dest.Store64(0, src.Load64(0));
		dest.Store64(8, src.Load64(8));
		dest.Store64(16, src.Load64(16));
		dest.Store64(24, src.Load64(24));
		dest.Store64(32, src.Load64(32));
		dest.Store64(40, src.Load64(40));
	}

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public static void MemoryCopy_64(Pointer dest, Pointer src)
	{
		dest.Store64(0, src.Load64(0));
		dest.Store64(8, src.Load64(8));
		dest.Store64(16, src.Load64(16));
		dest.Store64(24, src.Load64(24));
		dest.Store64(32, src.Load64(32));
		dest.Store64(40, src.Load64(40));
		dest.Store64(48, src.Load64(48));
		dest.Store64(56, src.Load64(56));
	}

	[MethodImpl(MethodImplOptions.InternalCall)]
	private static extern bool RequiresAlignedMemoryAccess();

	[MethodImpl(MethodImplOptions.NoInlining)] // TODO: AggressiveInlining
	public static void MemoryCopy(Pointer dest, Pointer src, uint count)
	{
		if (count == 0 || dest == src)
			return;

		var destAddress = dest.ToUInt64();
		var srcAddress = src.ToUInt64();
		var backward = destAddress > srcAddress && destAddress - srcAddress < count;
		var overlap = backward || (srcAddress > destAddress && srcAddress - destAddress < count);
		var aligned = RequiresAlignedMemoryAccess();

		// Different alignments cannot be fixed by advancing both pointers equally.
		if (aligned && ((GetAddressLow32(dest) ^ GetAddressLow32(src)) & 3u) != 0)
		{
			if (backward)
			{
				while (count != 0)
				{
					count--;
					dest.Store8(count, src.Load8(count));
				}
			}
			else
			{
				for (var i = 0u; i < count; i++)
					dest.Store8(i, src.Load8(i));
			}

			return;
		}

		if (backward)
		{
			if (aligned)
			{
				while (count != 0 && ((GetAddressLow32(dest) + count) & 3u) != 0)
				{
					count--;
					dest.Store8(count, src.Load8(count));
				}
			}

			while (count >= 8)
			{
				count -= 8;
				dest.Store64(count, src.Load64(count));
			}

			if (aligned)
			{
				while (count != 0)
				{
					count--;
					dest.Store8(count, src.Load8(count));
				}
			}
			else
			{
				if (count >= 4)
				{
					count -= 4;
					dest.Store32(count, src.Load32(count));
				}

				if (count >= 2)
				{
					count -= 2;
					dest.Store16(count, src.Load16(count));
				}

				if (count != 0)
					dest.Store8(0, src.Load8(0));
			}

			return;
		}

		var offset = 0u;
		if (aligned)
		{
			while (offset < count && ((GetAddressLow32(dest) + offset) & 3u) != 0)
			{
				dest.Store8(offset, src.Load8(offset));
				offset++;
			}
		}

		while (count - offset >= 8)
		{
			dest.Store64(offset, src.Load64(offset));
			offset += 8;
		}

		if (aligned)
		{
			while (offset < count)
			{
				dest.Store8(offset, src.Load8(offset));
				offset++;
			}

			return;
		}

		// Re-reading a previously copied chunk is safe only for disjoint ranges.
		if (!overlap)
		{
			if (count >= 8 && offset != count)
			{
				var last = count - 8;
				dest.Store64(last, src.Load64(last));
				return;
			}

			if (count >= 4 && count < 8)
			{
				dest.Store32(0, src.Load32(0));
				dest.Store32(count - 4, src.Load32(count - 4));
				return;
			}

			if (count >= 2 && count < 4)
			{
				dest.Store16(0, src.Load16(0));
				dest.Store16(count - 2, src.Load16(count - 2));
				return;
			}
		}

		if (count - offset >= 4)
		{
			dest.Store32(offset, src.Load32(offset));
			offset += 4;
		}

		if (count - offset >= 2)
		{
			dest.Store16(offset, src.Load16(offset));
			offset += 2;
		}

		if (offset != count)
			dest.Store8(offset, src.Load8(offset));
	}

	public static void MemorySet(Pointer dest, byte value, uint count)
	{
		for (var i = 0; i < count; i++)
		{
			dest.Store8(i, value);
		}
	}

	public static void MemorySet(Pointer dest, ushort value, uint count)
	{
		for (var i = 0; i < count; i += 2)
		{
			dest.Store16(i, value);
		}
	}

	public static void MemorySet(Pointer dest, uint value, uint count)
	{
		for (var i = 0; i < count; i += 4)
		{
			dest.Store32(i, value);
		}
	}

	[MethodImpl(MethodImplOptions.InternalCall)]
	private static extern uint GetAddressLow32(Pointer address);

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public static void MemoryClear(Pointer dest, uint count)
	{
		var prefix = (4u - (GetAddressLow32(dest) & 3u)) & 3u;
		if (prefix > count)
			prefix = count;

		var wordEnd = count - ((count - prefix) & 3u);
		var i = 0u;

		for (; i < prefix; i++)
			Intrinsic.Store8(dest, i, 0);

		for (; i < wordEnd; i += 4)
			Intrinsic.Store32(dest, i, 0);

		for (; i < count; i++)
			Intrinsic.Store8(dest, i, 0);
	}

	#endregion Memory Manipulation

	#region Virtual Machine

	public static Pointer GetTypeDefinition(object obj)
	{
		var address = Intrinsic.GetObjectAddress(obj);
		return address.LoadPointer(-Pointer.Size);
	}

	public static Pointer GetTypeDefinition(Pointer obj)
	{
		return obj.LoadPointer(-Pointer.Size);
	}

	public static Pointer GetObjectLockAndStatus(object obj)
	{
		var address = Intrinsic.GetObjectAddress(obj);

		return address - Pointer.Size - 4;
	}

	public static Pointer GetObjectHashValue(object obj)
	{
		var address = Intrinsic.GetObjectAddress(obj);

		return address - Pointer.Size - 4 - 4;
	}

	public static bool IsTypeInInheritanceChain(TypeDefinition typeDefinition, TypeDefinition chain)
	{
		while (!chain.IsNull)
		{
			if (chain.Handle == typeDefinition.Handle)
				return true;

			chain = chain.ParentType;
		}

		return false;
	}

	/// <summary>
	/// Determines whether <paramref name="typeDefinition" /> is reachable from
	/// <paramref name="chain" /> through the inheritance chain or through a variance
	/// conversion (delegate variance and array covariance).
	/// </summary>
	public static bool IsTypeCompatible(TypeDefinition typeDefinition, TypeDefinition chain)
	{
		if (IsTypeInInheritanceChain(typeDefinition, chain))
			return true;

		// Interface elements are checked through the interfaces implemented by the value.
		if ((typeDefinition.Attributes & System.Reflection.TypeAttributes.Interface) != 0)
			return ImplementsInterface(typeDefinition, chain);

		// Walk the inheritance chain looking for a type whose variant table contains the target.
		while (!chain.IsNull)
		{
			if (IsTypeInVariantTable(typeDefinition, chain.VariantTypeTable))
				return true;

			chain = chain.ParentType;
		}

		return false;
	}

	private static bool ImplementsInterface(TypeDefinition interfaceType, TypeDefinition chain)
	{
		while (!chain.IsNull)
		{
			var slotTable = chain.SlotTable;

			if (!slotTable.IsNull)
			{
				uint count = slotTable.Load32();
				var entry = slotTable + Pointer.Size; // skip count

				for (uint i = 0; i < count; i++)
				{
					var methodTablePointer = entry.LoadPointer(Pointer.Size * (int)i);

					if (methodTablePointer.IsNull)
						continue;

					// Interface method table: count, interface type, method definitions.
					var implementedInterface = new TypeDefinition(methodTablePointer.LoadPointer(Pointer.Size));

					if (implementedInterface.Handle == interfaceType.Handle)
						return true;
				}
			}

			chain = chain.ParentType;
		}

		return false;
	}

	private static bool IsTypeInVariantTable(TypeDefinition typeDefinition, Pointer variantTypeTable)
	{
		if (variantTypeTable.IsNull)
			return false;

		uint count = variantTypeTable.Load32();

		var entry = variantTypeTable + Pointer.Size; // skip count

		for (uint i = 0; i < count; i++)
		{
			var variant = new TypeDefinition(entry.LoadPointer(Pointer.Size * (int)i));

			if (variant.Handle == typeDefinition.Handle)
				return true;
		}

		return false;
	}

	public static object IsInstanceOfType(RuntimeTypeHandle handle, object obj)
	{
		if (obj == null)
			return null;

		var objTypeDefinition = new TypeDefinition(GetTypeDefinition(obj));
		var typeDefinition = new TypeDefinition(new Pointer(handle.Value));

		if (IsTypeCompatible(typeDefinition, objTypeDefinition))
			return obj;

		return null;
	}

	public static object IsInstanceOfInterfaceType(int interfaceSlot, object obj)
	{
		if (obj == null)
			return null;

		var objTypeDefinition = new TypeDefinition(GetTypeDefinition(obj));

		var bitmap = objTypeDefinition.Bitmap;

		if (bitmap.IsNull)
			return null;

		int index = interfaceSlot / 32;
		int bit = interfaceSlot % 32;

		uint value = bitmap.Load32(index * 4);
		uint result = value & (uint)(1 << bit);

		if (result == 0)
			return null;

		return obj;
	}

	/// <summary>
	/// Performs a checked cast to a class, delegate or array type. Throws
	/// <see cref="InvalidCastException" /> when the object is not compatible.
	/// </summary>
	public static object CastClass(RuntimeTypeHandle handle, object obj)
	{
		if (obj == null)
			return null;

		var objTypeDefinition = new TypeDefinition(GetTypeDefinition(obj));
		var typeDefinition = new TypeDefinition(new Pointer(handle.Value));

		if (IsTypeCompatible(typeDefinition, objTypeDefinition))
			return obj;

		ThrowInvalidCastException();

		return null;
	}

	/// <summary>
	/// Performs a checked cast to an interface type. Throws
	/// <see cref="InvalidCastException" /> when the object does not implement the interface.
	/// </summary>
	public static object CastClassInterface(int interfaceSlot, object obj)
	{
		if (obj == null)
			return null;

		var objTypeDefinition = new TypeDefinition(GetTypeDefinition(obj));

		var bitmap = objTypeDefinition.Bitmap;

		if (!bitmap.IsNull)
		{
			int index = interfaceSlot / 32;
			int bit = interfaceSlot % 32;

			uint value = bitmap.Load32(index * 4);

			if ((value & (uint)(1 << bit)) != 0)
				return obj;
		}

		ThrowInvalidCastException();

		return null;
	}

	/// <summary>
	/// Verifies that storing <paramref name="value" /> into <paramref name="array" /> is legal.
	/// The array's element type is read from its runtime type definition, so array covariance
	/// is honoured. Throws <see cref="ArrayTypeMismatchException" /> when the value's type is
	/// not compatible with the array's element type.
	/// </summary>
	public static void CheckArrayStore(object array, object value)
	{
		if (value == null || array == null)
			return;

		var arrayTypeDefinition = new TypeDefinition(GetTypeDefinition(array));
		var elementTypeDefinition = arrayTypeDefinition.ElementType;

		if (elementTypeDefinition.IsNull)
			return;

		var valueTypeDefinition = new TypeDefinition(GetTypeDefinition(value));

		if (IsTypeCompatible(elementTypeDefinition, valueTypeDefinition))
			return;

		ThrowArrayTypeMismatchException();
	}

	#endregion Virtual Machine

	#region Metadata

	public static MethodDefinition GetMethodDefinition(Pointer address)
	{
		var table = Intrinsic.GetMethodLookupTable();
		uint entries = table.Load32();

		table += Pointer.Size; // skip count

		while (entries > 0)
		{
			var addr = table.LoadPointer();
			uint size = table.Load32(Pointer.Size);

			if (address >= addr && address < addr + size)
			{
				return new MethodDefinition(table.LoadPointer(Pointer.Size * 2));
			}

			table += Pointer.Size * 3;

			entries--;
		}

		return new MethodDefinition(Pointer.Zero);
	}

	public static MethodDefinition GetMethodDefinitionViaMethodExceptionLookup(Pointer address)
	{
		var table = Intrinsic.GetMethodExceptionLookupTable();

		if (table.IsNull)
		{
			return new MethodDefinition(Pointer.Zero);
		}

		uint entries = table.Load32();

		table += Pointer.Size;

		while (entries > 0)
		{
			var addr = table.LoadPointer();
			uint size = table.Load32(Pointer.Size);

			if (address >= addr && address < addr + size)
			{
				return new MethodDefinition(table.LoadPointer(Pointer.Size * 2));
			}

			table += Pointer.Size * 3;

			entries--;
		}

		return new MethodDefinition(Pointer.Zero);
	}

	[MethodImpl(MethodImplOptions.NoInlining)]
	public static ProtectedRegionDefinition GetProtectedRegionEntryByAddress(Pointer address, TypeDefinition exceptionType, MethodDefinition methodDef)
	{
		var protectedRegionTable = methodDef.ProtectedRegionTable;

		if (protectedRegionTable.IsNull)
		{
			return new ProtectedRegionDefinition(Pointer.Zero);
		}

		var method = methodDef.Method;

		if (method.IsNull)
		{
			return new ProtectedRegionDefinition(Pointer.Zero);
		}

		uint offset = (uint)method.GetOffset(address);
		uint entries = protectedRegionTable.NumberOfRegions;

		var protectedRegionDefinition = new ProtectedRegionDefinition(Pointer.Zero);
		uint currentStart = uint.MinValue;
		uint currentEnd = uint.MaxValue;
		uint entry = 0;

		while (entry < entries)
		{
			var prDef = protectedRegionTable.GetProtectedRegionDefinition(entry);

			uint start = prDef.StartOffset;
			uint end = prDef.EndOffset;

			if (offset >= start && offset < end && start >= currentStart && end < currentEnd)
			{
				var handlerType = prDef.HandlerType;
				var exType = prDef.ExceptionType;

				// If the handler is a finally clause, accept without testing
				// If the handler is a exception clause, accept if the exception type is in the is within the inheritance chain of the exception object
				if (handlerType == ExceptionHandlerType.Finally || handlerType == ExceptionHandlerType.Fault ||
					(handlerType == ExceptionHandlerType.Exception && Runtime.Internal.IsTypeInInheritanceChain(exType, exceptionType)))
				{
					protectedRegionDefinition = prDef;
					currentStart = start;
					currentEnd = end;
				}
			}

			entry++;
		}

		return protectedRegionDefinition;
	}

	public static bool RequiresTwoPhaseDispatch(MethodDefinition method)
	{
		var table = method.ProtectedRegionTable;
		if (table.IsNull)
			return false;

		for (uint index = 0; index < table.NumberOfRegions; index++)
		{
			var type = table.GetProtectedRegionDefinition(index).HandlerType;
			if (type == ExceptionHandlerType.Filter || type == ExceptionHandlerType.Fault)
				return true;
		}

		return false;
	}

	public static bool IsOffsetWithinProtectedRegion(uint offset, ProtectedRegionDefinition region)
	{
		return offset >= region.StartOffset && offset < region.EndOffset;
	}

	public static bool IsExceptionHandlerMatch(ProtectedRegionDefinition region, TypeDefinition exceptionType)
	{
		return (region.HandlerType == ExceptionHandlerType.Exception || region.HandlerType == ExceptionHandlerType.Filter)
			&& (region.ExceptionType.IsNull || IsTypeInInheritanceChain(region.ExceptionType, exceptionType));
	}

	public static bool IsExceptionCleanup(ProtectedRegionDefinition region)
	{
		return region.HandlerType == ExceptionHandlerType.Finally || region.HandlerType == ExceptionHandlerType.Fault;
	}

	#endregion Metadata

	#region Internal

	[MethodImpl(MethodImplOptions.NoInlining)]
	public static Pointer GetPreviousStackFrame(Pointer stackFrame)
	{
		if (stackFrame < new Pointer(0x1000))
		{
			return Pointer.Zero;
		}

		return stackFrame.LoadPointer();
	}

	[MethodImpl(MethodImplOptions.NoInlining)]
	public static Pointer GetStackFrame(uint depth)
	{
		return GetStackFrame(depth + 1, Pointer.Zero);
	}

	[MethodImpl(MethodImplOptions.NoInlining)]
	public static Pointer GetStackFrame(uint depth, Pointer stackFrame)
	{
		if (stackFrame.IsNull)
		{
			stackFrame = Intrinsic.GetStackFrame();
		}

		while (depth > 0)
		{
			depth--;

			stackFrame = GetPreviousStackFrame(stackFrame);

			if (stackFrame.IsNull)
			{
				return Pointer.Zero;
			}
		}

		return stackFrame;
	}

	[MethodImpl(MethodImplOptions.NoInlining)]
	public static Pointer GetReturnAddressFromStackFrame(Pointer stackframe)
	{
		if (stackframe < new Pointer(0x1000))
		{
			return Pointer.Zero;
		}

		return stackframe.LoadPointer(Pointer.Size);
	}

	[MethodImpl(MethodImplOptions.NoInlining)]
	public static void SetReturnAddressForStackFrame(Pointer stackframe, uint value)
	{
		stackframe.Store32(Pointer.Size, value);
	}

	[MethodImpl(MethodImplOptions.NoInlining)]
	public static MethodDefinition GetMethodDefinitionFromStackFrameDepth(uint depth)
	{
		return GetMethodDefinitionFromStackFrameDepth(depth, Pointer.Zero);
	}

	[MethodImpl(MethodImplOptions.NoInlining)]
	public static MethodDefinition GetMethodDefinitionFromStackFrameDepth(uint depth, Pointer stackFrame)
	{
		if (stackFrame.IsNull)
		{
			stackFrame = Intrinsic.GetStackFrame();
		}

		stackFrame = GetStackFrame(depth + 0, stackFrame);

		var address = GetReturnAddressFromStackFrame(stackFrame);

		return GetMethodDefinition(address);
	}

	public static SimpleStackTraceEntry GetStackTraceEntry(uint depth, Pointer stackFrame, Pointer eip)
	{
		var entry = new SimpleStackTraceEntry();

		Pointer address;

		if (depth == 0 && !eip.IsNull)
		{
			address = eip;
		}
		else
		{
			if (stackFrame.IsNull)
			{
				stackFrame = Intrinsic.GetStackFrame();
			}

			if (!eip.IsNull)
			{
				depth--;
			}

			stackFrame = GetStackFrame(depth, stackFrame);

			address = GetReturnAddressFromStackFrame(stackFrame);
		}

		var methodDef = GetMethodDefinition(address);

		if (methodDef.IsNull)
			return entry;

		entry.MethodDefinition = methodDef;
		entry.Offset = (uint)methodDef.Method.GetOffset(address);
		return entry;
	}

	#endregion Internal

	public static void ReportUnhandledException(Pointer exceptionObject, uint depth, Pointer stackFrame, ulong cr0, ulong cr2, ulong cr3, ulong cr4)
	{
		System.Environment.FailFast("Unhandled managed exception; depth=" + depth);
	}

	public static void Fault(uint code, uint extra = 0)
	{
		const string digits = "0123456789ABCDEF";
		var hexadecimal = new char[10];
		hexadecimal[0] = '0';
		hexadecimal[1] = 'x';
		for (var index = 0; index < 8; index++)
			hexadecimal[index + 2] = digits[(int)((code >> ((7 - index) * 4)) & 15)];

		System.Environment.FailFast("Runtime fault: " + new string(hexadecimal) + "; extra=" + extra);
	}

	#region Throw Exceptions

	public static void ThrowIndexOutOfRangeException()
	{
		throw new IndexOutOfRangeException();
	}

	[MethodImpl(MethodImplOptions.NoInlining)]
	public static void ThrowOverflowException()
	{
		throw new OverflowException();
	}

	[MethodImpl(MethodImplOptions.NoInlining)]
	public static void ThrowDivideByZeroException()
	{
		throw new DivideByZeroException();
	}

	[MethodImpl(MethodImplOptions.NoInlining)]
	public static void ThrowNullReferenceException()
	{
		throw new NullReferenceException();
	}

	[MethodImpl(MethodImplOptions.NoInlining)]
	public static void ThrowInvalidCastException()
	{
		throw new InvalidCastException();
	}

	[MethodImpl(MethodImplOptions.NoInlining)]
	public static void ThrowArrayTypeMismatchException()
	{
		throw new ArrayTypeMismatchException();
	}

	#endregion Throw Exceptions
}
