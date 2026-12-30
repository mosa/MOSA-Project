// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Runtime.InteropServices;
using Mosa.Kernel.BareMetal.BootMemory;
using Mosa.Runtime;
using Mosa.Runtime.x64;

namespace Mosa.Kernel.BareMetal.x64;

#pragma warning disable CA1060 // The MOSA compiler recognizes this intrinsic declaration by its import name.
[NoSafePoint]
internal static class X64ProcessorTables
{
	private const uint TssSize = 104;
	private const ulong GsBaseMsr = 0xC0000101;
	private const uint PageCount = 2;
	private static Pointer sourceGdt;
	private static ushort sourceGdtLimit;
	private static ushort codeSelector;
	private static Pointer[] gdtDescriptors;
	private static Pointer[] tss;
	private static Pointer[] gsData;
	private static Pointer[] idtDescriptors;

	[DllImport("Mosa.Compiler.x64.Intrinsic::WrMSR")]
	private static extern void WriteMsr(ulong index, ulong low, ulong high);

	internal static bool Initialize(int processorCount)
	{
		if (processorCount < 1 || processorCount > 256)
			return false;

		var descriptor = BootPageAllocator.AllocatePage();
		if (!PageTable.IsWritableRange(descriptor, Page.Size))
			return false;
		Native.Sgdt(descriptor.ToUInt64());
		sourceGdtLimit = descriptor.Load16(0);
		sourceGdt = new Pointer(descriptor.Load64(2));
		codeSelector = (ushort)Native.GetCS();
		if (sourceGdt.IsNull || sourceGdtLimit >= Page.Size || codeSelector + 7 > sourceGdtLimit ||
			!PageTable.TryGetPhysicalAddressFromVirtual(sourceGdt, out _))
			return false;

		gdtDescriptors = new Pointer[processorCount];
		tss = new Pointer[processorCount];
		gsData = new Pointer[processorCount];
		idtDescriptors = new Pointer[processorCount];
		return true;
	}

	internal static bool Prepare(int slot, uint apicId, Pointer stackTop)
	{
		if (gdtDescriptors == null || slot < 0 || slot >= gdtDescriptors.Length || stackTop.IsNull)
			return false;

		var gdt = BootPageAllocator.AllocatePages(PageCount);
		var taskState = BootPageAllocator.AllocatePage();
		var perCpu = BootPageAllocator.AllocatePage();
		var idt = BootPageAllocator.AllocatePage();
		var idtr = BootPageAllocator.AllocatePage();
		if (!PageTable.IsWritableRange(gdt, Page.Size * PageCount) || !PageTable.IsWritableRange(taskState, Page.Size) ||
			!PageTable.IsWritableRange(perCpu, Page.Size) || !PageTable.IsWritableRange(idt, Page.Size) ||
			!PageTable.IsWritableRange(idtr, Page.Size))
			return false;

		var taskStateOffset = ((uint)sourceGdtLimit + 1 + 7) & ~7U;
		var newLimit = taskStateOffset + 15;
		if (taskStateOffset > Page.Size * PageCount - 16 || newLimit > ushort.MaxValue)
			return false;

		for (var offset = 0u; offset <= sourceGdtLimit; offset++)
			(gdt + 16 + offset).Store8(0, sourceGdt.Load8(offset));
		gdt.Store16(0, (ushort)newLimit);
		gdt.Store64(2, (gdt + 16).ToUInt64());

		Page.ClearPage(taskState);
		taskState.Store64(4, stackTop.ToUInt64());
		taskState.Store16(102, (ushort)TssSize);
		var taskDescriptor = gdt + 16 + taskStateOffset;
		var taskAddress = taskState.ToUInt64();
		taskDescriptor.Store16(0, (ushort)(TssSize - 1));
		taskDescriptor.Store8(2, (byte)taskAddress);
		taskDescriptor.Store8(3, (byte)(taskAddress >> 8));
		taskDescriptor.Store8(4, (byte)(taskAddress >> 16));
		taskDescriptor.Store8(5, 0x89);
		taskDescriptor.Store8(6, 0);
		taskDescriptor.Store8(7, (byte)(taskAddress >> 24));
		taskDescriptor.Store32(8, (uint)(taskAddress >> 32));
		taskDescriptor.Store32(12, 0);

		Page.ClearPage(perCpu);
		perCpu.Store32(0, (uint)slot);
		perCpu.Store32(4, apicId);
		perCpu.Store64(8, stackTop.ToUInt64());
		if (!IDT.PrepareProcessor(idt, idtr))
			return false;

		gdtDescriptors[slot] = gdt;
		tss[slot] = taskState;
		gsData[slot] = perCpu;
		idtDescriptors[slot] = idtr;
		return true;
	}

	internal static bool InstallDescriptorTables(int slot)
	{
		if (gdtDescriptors == null || slot < 0 || slot >= gdtDescriptors.Length || gdtDescriptors[slot].IsNull ||
			tss[slot].IsNull || gsData[slot].IsNull)
			return false;
		Native.Lgdt(gdtDescriptors[slot].ToUInt64());
		var selector = ((uint)sourceGdtLimit + 1 + 7) & ~7U;
		Native.Ltr(selector);
		var gsBase = gsData[slot].ToUInt64();
		WriteMsr(GsBaseMsr, (uint)gsBase, (uint)(gsBase >> 32));
		return true;
	}

	internal static bool ActivateInterrupts(int slot) => idtDescriptors != null && slot >= 0 && slot < idtDescriptors.Length &&
		IDT.SetupProcessor(idtDescriptors[slot]);

	internal static bool TryGetPreparedState(int slot, out Pointer stack, out Pointer gdt, out Pointer idt, out Pointer taskState, out Pointer perCpu)
	{
		stack = Pointer.Zero;
		gdt = Pointer.Zero;
		idt = Pointer.Zero;
		taskState = Pointer.Zero;
		perCpu = Pointer.Zero;
		if (gdtDescriptors == null || slot < 0 || slot >= gdtDescriptors.Length || gdtDescriptors[slot].IsNull ||
			idtDescriptors[slot].IsNull || tss[slot].IsNull || gsData[slot].IsNull)
			return false;

		gdt = new Pointer(gdtDescriptors[slot].Load64(2));
		idt = new Pointer(idtDescriptors[slot].Load64(2));
		taskState = tss[slot];
		perCpu = gsData[slot];
		stack = new Pointer(perCpu.Load64(8));
		return !stack.IsNull && !gdt.IsNull && !idt.IsNull;
	}

	internal static void SetSlot(int slot, int activeSlot)
	{
		if (gsData != null && slot >= 0 && slot < gsData.Length && !gsData[slot].IsNull)
			gsData[slot].Store32(0, (uint)activeSlot);
	}
}
