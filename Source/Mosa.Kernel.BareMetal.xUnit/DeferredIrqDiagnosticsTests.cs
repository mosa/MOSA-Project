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
		}
	}
}
