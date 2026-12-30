// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Xunit;

namespace Mosa.Kernel.BareMetal
{
	internal static class InterruptManager
	{
		internal static void ProcessInterrupt(uint vector, uint errorCode) => InterruptQueue.EnqueueCoalesced(vector);
	}
}

namespace Mosa.Kernel.BareMetal.xUnit
{
	public class DeferredIrqDiagnosticsTests
	{
		[Fact]
		public void CountsAllocationsOnlyInsideScopeAndReportsPicCommands()
		{
			Assert.False(DeferredIrqDiagnostics.Enabled);
			DeferredIrqDiagnostics.RecordIoApicClaim(43, true);
			DeferredIrqDiagnostics.RecordIoApicClaim(43, false);
			DeferredIrqDiagnostics.RecordSpurious();
			Assert.Equal(1u, DeferredIrqDiagnostics.TotalIoApicUnclaimed);
			Assert.Equal(1u, DeferredIrqDiagnostics.TotalSpurious);

			DeferredIrqDiagnostics.Initialize(2);
			DeferredIrqDiagnostics.RecordAllocation();
			var outer = DeferredIrqDiagnostics.Enter(33);
			DeferredIrqDiagnostics.RecordAllocation();
			var inner = DeferredIrqDiagnostics.Enter(34);
			DeferredIrqDiagnostics.RecordAllocation();
			DeferredIrqDiagnostics.Exit(inner);
			DeferredIrqDiagnostics.RecordAllocation();
			DeferredIrqDiagnostics.Exit(outer);
			DeferredIrqDiagnostics.RecordAllocation();

			Assert.Equal(3, DeferredIrqDiagnostics.GetAllocations(0));
			Assert.Equal(0, DeferredIrqDiagnostics.GetAllocations(1));
			Assert.Equal(1, DeferredIrqDiagnostics.GetReceived(33));
			Assert.Equal(1, DeferredIrqDiagnostics.GetReceived(34));
			DeferredIrqDiagnostics.RecordDispatch(33);
			Assert.Equal(1, DeferredIrqDiagnostics.GetDispatched(33));

			DeferredIrqDiagnostics.RecordPicDelivery(43);
			Assert.False(DeferredIrqDiagnostics.TryGetPicSnapshot(0, 43, out _, out _, out _));
			DeferredIrqDiagnostics.RecordPicEoi(43, true);
			DeferredIrqDiagnostics.RecordPicEoi(43, false);
			DeferredIrqDiagnostics.RecordPicFinish(43);
			DeferredIrqDiagnostics.RecordSpurious();
			Assert.True(DeferredIrqDiagnostics.TryGetPicSnapshot(0, 43, out var delivered, out var master, out var slave));
			Assert.Equal(1, delivered);
			Assert.Equal(1, master);
			Assert.Equal(1, slave);
			Assert.Equal(1, DeferredIrqDiagnostics.GetSpurious(0));
			Assert.True(DeferredIrqDiagnostics.TryGetPicSnapshot(1, 43, out delivered, out master, out slave));
			Assert.Equal(0, delivered);
			Assert.Equal(0, master);
			Assert.Equal(0, slave);

			DeferredIrqDiagnostics.RecordPicEoi(43, false);
			Assert.True(DeferredIrqDiagnostics.TryGetPicSnapshot(0, 43, out delivered, out master, out slave));
			Assert.Equal(1, delivered);
			Assert.Equal(2, master);
			Assert.Equal(1, slave);

			DeferredIrqDiagnostics.RecordIoApicDelivery(244);
			Assert.False(DeferredIrqDiagnostics.TryGetIoApicSnapshot(0, 244, out _, out _, out _, out _));
			DeferredIrqDiagnostics.RecordIoApicClaim(244, true);
			DeferredIrqDiagnostics.RecordIoApicEoi(244);
			DeferredIrqDiagnostics.RecordIoApicFinish(244);
			DeferredIrqDiagnostics.RecordIoApicDelivery(244);
			DeferredIrqDiagnostics.RecordIoApicClaim(244, false);
			DeferredIrqDiagnostics.RecordIoApicEoi(244);
			DeferredIrqDiagnostics.RecordIoApicFinish(244);
			Assert.True(DeferredIrqDiagnostics.TryGetIoApicSnapshot(0, 244, out delivered, out var claimed, out var unclaimed, out var eoi));
			Assert.Equal(2, delivered);
			Assert.Equal(1, claimed);
			Assert.Equal(1, unclaimed);
			Assert.Equal(2, eoi);
			Assert.Equal(2u, DeferredIrqDiagnostics.TotalIoApicUnclaimed);
			Assert.Equal(2u, DeferredIrqDiagnostics.TotalSpurious);
			Assert.True(DeferredIrqDiagnostics.TryGetIoApicSnapshot(1, 244, out delivered, out claimed, out unclaimed, out eoi));
			Assert.Equal(0, delivered);
			Assert.Equal(0, claimed);
			Assert.Equal(0, unclaimed);
			Assert.Equal(0, eoi);
			Assert.False(DeferredIrqDiagnostics.TryGetIoApicSnapshot(0, 245, out _, out _, out _, out _));
			DeferredIrqDiagnostics.RecordIoApicEoi(244);
			Assert.True(DeferredIrqDiagnostics.TryGetIoApicSnapshot(0, 244, out delivered, out claimed, out unclaimed, out eoi));
			Assert.Equal(2, delivered);
			Assert.Equal(3, eoi);
		}
	}
}
