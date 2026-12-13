// Copyright (c) MOSA Project. Licensed under the New BSD License.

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

	private const string TrampolineHex = "fafc6631c08cc866c1e0046689c32e66a3ee002e668106ee00490000002ec706f20008006689d86605d00000002e66a3ea002e660f0116e8000f20c06683c8010f22c02e66ff2eee0066b810008ed88ec08ed0be3412cdab813e324d5041755f837e040175598b460ca9ff0f0000754f0f22d80f20c00d000000800f22c08b461c3d000000f07237c74618020000008b46083b46207528c74618030000008b66143b661076198b461c8b4020c1e8183b4608750bc7461804000000faf4ebfcc74618fffffffffaf4ebf59090909090900000000000000000ffff0000009acf00ffff00000092cf0017";

	public static void Start()
	{
		if (startupAttempted)
			return;

		startupAttempted = true;
		onlineCount = 0;
		attemptedCount = 0;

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
		var length = TrampolineHex.Length / 2;
		if (length > 512)
			Debug.Fatal();

		destination.Clear(512);
		for (var index = 0; index < length; index++)
			destination.Store8((uint)index, (byte)((HexValue(TrampolineHex[index * 2]) << 4) | HexValue(TrampolineHex[index * 2 + 1])));

		destination.Store32(HandoffPatchOffset, handoff.ToUInt32());
	}

	private static uint HexValue(char value)
	{
		if (value >= '0' && value <= '9')
			return (uint)(value - '0');
		if (value >= 'a' && value <= 'f')
			return (uint)(value - 'a' + 10);
		if (value >= 'A' && value <= 'F')
			return (uint)(value - 'A' + 10);
		return 0;
	}
}
