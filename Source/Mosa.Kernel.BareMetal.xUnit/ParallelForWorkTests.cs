// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Kernel.BareMetal;
using Xunit;

namespace Mosa.Kernel.BareMetal.xUnit;

public class ParallelForWorkTests
{
	[Fact]
	public async Task ParticipantsExecuteEveryIndexOnce()
	{
		var visits = new int[1000];
		var work = new ParallelForWork(0, visits.Length, index => Interlocked.Increment(ref visits[index]));
		var workers = Enumerable.Range(0, 3).Select(_ => Task.Run(work.RunWorker)).ToArray();
		work.Run();
		await Task.WhenAll(workers).WaitAsync(TimeSpan.FromSeconds(10));
		Assert.All(visits, count => Assert.Equal(1, count));
		Assert.Equal(3, work.CompletedWorkers);
		Assert.Null(work.Error);
	}

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public void FailureIsCapturedAndWorkersAlwaysComplete(bool workerFails)
	{
		var exception = new InvalidOperationException("failure");
		var calls = 0;
		var work = new ParallelForWork(0, 10, index =>
		{
			Interlocked.Increment(ref calls);
			throw exception;
		});
		if (workerFails)
			work.RunWorker();
		else
			work.Run();
		work.RunWorker();
		Assert.Same(exception, work.Error);
		Assert.Equal(1, calls);
		Assert.Equal(workerFails ? 2 : 1, work.CompletedWorkers);
	}
}
