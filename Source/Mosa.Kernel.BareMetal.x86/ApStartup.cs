// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Runtime.InteropServices;
using Mosa.Runtime;
using Mosa.Runtime.x86;

namespace Mosa.Kernel.BareMetal.x86;

internal static class ApStartup
{
	private const uint HandoffSize = 64;
	private const uint StackSize = 16384;
	private const uint HandoffPatchOffset = 84;
	private const uint WaitLimit = 100000;
	private const uint HandoffMagic = 0x41504D32;
	private const uint HandoffVersion = 1;
	private const uint StatusReady = 0;
	private const uint StatusIdentity = 2;
	private const uint StatusPaging = 3;
	private const uint StatusOnline = 4;

	private static int onlineCount;
	private static int attemptedCount;
	private static bool startupAttempted;

	[DllImport("Mosa.Compiler.x86.Intrinsic::GetApTrampoline")]
	private static extern Pointer GetApTrampoline();

	public static void Start()
	{
		if (startupAttempted)
			return;

		startupAttempted = true;
		onlineCount = 0;
		attemptedCount = 0;

		if (!BootSettings.EnableExperimentalSecondaryProcessorStartup)
		{
			Debug.WriteLine("x86.AP: startup disabled; use secondary-processors=1 to opt in");
			return;
		}

		if (!ProcessorTopology.TrampolinePageOwnershipVerified)
		{
			Debug.WriteLine("x86.AP: startup unavailable; trampoline page ownership is not verified");
			return;
		}

		if (!LocalAPIC.IsInitialized || !PageTable.TryGetVerifiedLocalApicMapping(out var apicMapping))
		{
			Debug.WriteLine("x86.AP: startup unavailable; verified local APIC attachment missing");
			return;
		}

		var trampolinePage = ProcessorTopology.TrampolinePage;
		var cr3 = PageTable.PageDirectory;
		if (trampolinePage.IsNull || !ProcessorTopology.TrampolinePageMappingVerified || cr3.IsNull)
		{
			Debug.WriteLine("x86.AP: startup unavailable; trampoline or page directory not verified");
			return;
		}

		var vector = trampolinePage.ToUInt32() >> 12;
		if (trampolinePage.ToUInt32() + 512u < trampolinePage.ToUInt32() || vector == 0 || vector > 0xFF)
		{
			Debug.WriteLine("x86.AP: startup unavailable; invalid SIPI vector");
			return;
		}

		for (var index = 0; index < ProcessorTopology.Count; index++)
		{
			if (!ProcessorTopology.IsEnabled(index) || ProcessorTopology.IsX2Apic(index))
				continue;

			var apicId = ProcessorTopology.GetApicId(index);
			if (apicId == ProcessorTopology.BootstrapApicId)
				continue;

			attemptedCount++;
			StartOneAp((byte)apicId, vector, cr3, apicMapping);
			// Even a parked or late AP may still execute from the shared trampoline.
			break;
		}

		Debug.WriteLine("x86.AP: attempted: ", (ulong)attemptedCount);
		Debug.WriteLine("x86.AP: online (parked): ", (ulong)onlineCount);
	}

	private static void StartOneAp(byte apicId, uint vector, Pointer cr3, Pointer apicMapping)
	{
		var handoff = AllocateAligned(HandoffSize, 16);
		var stackLow = AllocateAligned(StackSize, 16);
		var stackTop = stackLow + StackSize;
		if (handoff.IsNull || stackLow.IsNull || stackTop.ToUInt32() <= stackLow.ToUInt32())
		{
			Debug.WriteLine("x86.AP: allocation failed for APIC ID: ", (ulong)apicId);
			return;
		}

		CopyTrampoline(ProcessorTopology.TrampolinePage, handoff);

		handoff.Clear(HandoffSize);
		handoff.Store32(8, apicId);
		handoff.Store32(12, cr3.ToUInt32());
		handoff.Store32(16, stackLow.ToUInt32());
		handoff.Store32(20, stackTop.ToUInt32());
		handoff.Store32(24, StatusReady);
		handoff.Store32(28, apicMapping.ToUInt32());
		handoff.Store32(32, apicId);
		handoff.Store32(36, ProcessorTopology.TrampolinePage.ToUInt32());
		handoff.Store32(4, HandoffVersion);
		handoff.Store32(0, HandoffMagic);

		Debug.WriteLine("x86.AP: starting APIC ID: ", (ulong)apicId);
		if (!SendInit(apicId) || !SendStartup(apicId, vector))
		{
			Debug.WriteLine("x86.AP: startup IPI failed for APIC ID: ", (ulong)apicId);
			return;
		}

		var status = handoff.Load32(24);
		for (var attempt = 0u; attempt < WaitLimit && status != StatusOnline; attempt++)
		{
			Native.Pause();
			status = handoff.Load32(24);
		}

		if (status != StatusOnline)
		{
			Debug.WriteLine("x86.AP: parked acknowledgement failed for APIC ID: ", (ulong)apicId, " status: ", new Hex(status));
			return;
		}

		onlineCount++;
		Debug.WriteLine("x86.AP: parked APIC ID: ", (ulong)apicId);
	}

	private static bool SendInit(byte apicId)
	{
		var initAssert = LocalAPIC.IPI_DELIVERY_MODE_INIT | LocalAPIC.IPI_LEVEL_ASSERT | LocalAPIC.IPI_TRIGGER_LEVEL;
		if (!LocalAPIC.TrySendIpi(apicId, initAssert))
			return false;

		Delay();
		if (!LocalAPIC.TrySendIpi(apicId, LocalAPIC.IPI_DELIVERY_MODE_INIT))
			return false;

		Delay();
		return true;
	}

	private static bool SendStartup(byte apicId, uint vector)
	{
		if (!LocalAPIC.TrySendIpi(apicId, LocalAPIC.IPI_DELIVERY_MODE_STARTUP | vector))
			return false;

		Delay();
		if (!LocalAPIC.TrySendIpi(apicId, LocalAPIC.IPI_DELIVERY_MODE_STARTUP | vector))
			return false;

		Delay();
		return true;
	}

	private static void Delay()
	{
		for (var attempt = 0u; attempt < WaitLimit; attempt++)
			Native.Pause();
	}

	private static Pointer AllocateAligned(uint size, uint alignment)
	{
		var allocated = InitialGCMemory.AllocateMemory(size + alignment - 1);
		var address = (allocated.ToUInt32() + alignment - 1) & ~(alignment - 1);
		return new Pointer(address);
	}

	private static void CopyTrampoline(Pointer destination, Pointer handoff)
	{
		var source = GetApTrampoline();
		for (var index = 0u; index < 512; index++)
			destination.Store8(index, source.Load8(index));

		destination.Store32(HandoffPatchOffset, handoff.ToUInt32());
	}
}
