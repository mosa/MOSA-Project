// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Threading;
using System.Threading.Tasks;
using Mosa.Kernel.BareMetal;
using Xunit;

namespace Mosa.Kernel.BareMetal.xUnit;

public class ProcessorAdmissionTests
{
	[Fact]
	public async Task StartAndRevocationHaveExactlyOneWinner()
	{
		for (var iteration = 0; iteration < 1000; iteration++)
		{
			var state = 0;
			using var start = new ManualResetEventSlim();
			var starter = Task.Run(() => { start.Wait(); return ProcessorAdmission.TryStart(ref state); });
			var revoker = Task.Run(() => { start.Wait(); return ProcessorAdmission.TryRevoke(ref state); });

			start.Set();
			await Task.WhenAll(starter, revoker);

			if (revoker.Result)
			{
				Assert.Equal(-1, starter.Result);
				Assert.Equal(-1, state);
				Assert.Equal(-1, ProcessorAdmission.TryStart(ref state));
			}
			else
			{
				Assert.Equal(0, starter.Result);
				Assert.Equal(1, state);
				Assert.False(ProcessorAdmission.TryRevoke(ref state));
			}
		}
	}
}
