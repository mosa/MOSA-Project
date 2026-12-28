// Copyright (c) MOSA Project. Licensed under the New BSD License.

namespace Mosa.Runtime;

/// <summary>
/// Native-only exception dispatch state shared with architecture funclet sequences.
/// </summary>
public struct ExceptionDispatchContext
{
	private Pointer ptr;

	public ExceptionDispatchContext(Pointer ptr) => this.ptr = ptr;

	public Pointer Address => ptr;
	public Pointer StackPointer { get => ptr.LoadPointer(ExceptionDispatchLayout.StackPointerOffset); set => ptr.StorePointer(ExceptionDispatchLayout.StackPointerOffset, value); }
	public Pointer FramePointer { get => ptr.LoadPointer(ExceptionDispatchLayout.FramePointerOffset(Pointer.Size)); set => ptr.StorePointer(ExceptionDispatchLayout.FramePointerOffset(Pointer.Size), value); }
	public Pointer LinkRegister { get => ptr.LoadPointer(ExceptionDispatchLayout.LinkRegisterOffset(Pointer.Size)); set => ptr.StorePointer(ExceptionDispatchLayout.LinkRegisterOffset(Pointer.Size), value); }
	public Pointer ProtectedFrame { get => ptr.LoadPointer(ExceptionDispatchLayout.ProtectedFrameOffset(Pointer.Size)); set => ptr.StorePointer(ExceptionDispatchLayout.ProtectedFrameOffset(Pointer.Size), value); }
	public Pointer Method { get => ptr.LoadPointer(ExceptionDispatchLayout.MethodOffset(Pointer.Size)); set => ptr.StorePointer(ExceptionDispatchLayout.MethodOffset(Pointer.Size), value); }
	public Pointer CurrentRegion { get => ptr.LoadPointer(ExceptionDispatchLayout.CurrentRegionOffset(Pointer.Size)); set => ptr.StorePointer(ExceptionDispatchLayout.CurrentRegionOffset(Pointer.Size), value); }
	public Pointer AcceptedRegion { get => ptr.LoadPointer(ExceptionDispatchLayout.AcceptedRegionOffset(Pointer.Size)); set => ptr.StorePointer(ExceptionDispatchLayout.AcceptedRegionOffset(Pointer.Size), value); }
	public Pointer AcceptedFrame { get => ptr.LoadPointer(ExceptionDispatchLayout.AcceptedFrameOffset(Pointer.Size)); set => ptr.StorePointer(ExceptionDispatchLayout.AcceptedFrameOffset(Pointer.Size), value); }
	public uint AddressOffset { get => ptr.Load32(ExceptionDispatchLayout.ScalarOffset(Pointer.Size)); set => ptr.Store32(ExceptionDispatchLayout.ScalarOffset(Pointer.Size), value); }
	public int ContextSlotOffset { get => unchecked((int)ptr.Load32(ExceptionDispatchLayout.ContextSlotOffset(Pointer.Size))); set => ptr.Store32(ExceptionDispatchLayout.ContextSlotOffset(Pointer.Size), unchecked((uint)value)); }
	public uint Phase { get => ptr.Load32(ExceptionDispatchLayout.ScalarOffset(Pointer.Size) + 8); set => ptr.Store32(ExceptionDispatchLayout.ScalarOffset(Pointer.Size) + 8, value); }
	public int ObjectSlotOffset { get => unchecked((int)ptr.Load32(ExceptionDispatchLayout.ObjectSlotOffset(Pointer.Size))); set => ptr.Store32(ExceptionDispatchLayout.ObjectSlotOffset(Pointer.Size), unchecked((uint)value)); }
	public Pointer SavedException { get => ptr.LoadPointer(ExceptionDispatchLayout.SavedExceptionOffset(Pointer.Size)); set => ptr.StorePointer(ExceptionDispatchLayout.SavedExceptionOffset(Pointer.Size), value); }
	public Pointer SavedLeaveTarget { get => ptr.LoadPointer(ExceptionDispatchLayout.SavedLeaveTargetOffset(Pointer.Size)); set => ptr.StorePointer(ExceptionDispatchLayout.SavedLeaveTargetOffset(Pointer.Size), value); }
	public Pointer SavedLink { get => ptr.LoadPointer(ExceptionDispatchLayout.SavedLinkOffset(Pointer.Size)); set => ptr.StorePointer(ExceptionDispatchLayout.SavedLinkOffset(Pointer.Size), value); }
	public Pointer PreviousContext { get => ptr.LoadPointer(ExceptionDispatchLayout.PreviousContextOffset(Pointer.Size)); set => ptr.StorePointer(ExceptionDispatchLayout.PreviousContextOffset(Pointer.Size), value); }
	public Pointer PreviousObject { get => ptr.LoadPointer(ExceptionDispatchLayout.PreviousObjectOffset(Pointer.Size)); set => ptr.StorePointer(ExceptionDispatchLayout.PreviousObjectOffset(Pointer.Size), value); }
	public uint CompletionStatus { get => ptr.Load32(ExceptionDispatchLayout.CompletionStatusOffset(Pointer.Size)); set => ptr.Store32(ExceptionDispatchLayout.CompletionStatusOffset(Pointer.Size), value); }
}

public struct ExceptionDispatchContextStorage
{
	public Pointer Word0;
	public Pointer Word1;
	public Pointer Word2;
	public Pointer Word3;
	public Pointer Word4;
	public Pointer Word5;
	public Pointer Word6;
	public Pointer Word7;
	public uint Word8;
	public uint Word9;
	public uint Word10;
	public uint Word11;
	public Pointer Word12;
	public Pointer Word13;
	public Pointer Word14;
	public Pointer Word15;
	public Pointer Word16;
	public uint Word17;
}
