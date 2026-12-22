// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System;
using System.Threading;
using Mosa.Runtime;

namespace Mosa.Kernel.BareMetal;

[NoSafePoint]
internal sealed class ParallelForWork
{
	private readonly int endIndex;
	private readonly Action<int> action;
	private int nextIndex;
	private int completedWorkers;
	private int failed;
	internal Exception Error;

	internal int CompletedWorkers => Interlocked.CompareExchange(ref completedWorkers, 0, 0);

	internal ParallelForWork(int startIndex, int endIndex, Action<int> action)
	{
		this.endIndex = endIndex;
		this.action = action;
		nextIndex = startIndex;
	}

	internal void RunWorker()
	{
		try
		{
			Run();
		}
		finally
		{
			Interlocked.Increment(ref completedWorkers);
		}
	}

	internal void Run()
	{
		try
		{
			while (Interlocked.CompareExchange(ref failed, 0, 0) == 0)
			{
				var index = Interlocked.CompareExchange(ref nextIndex, 0, 0);
				if (index >= endIndex)
					return;
				if (Interlocked.CompareExchange(ref nextIndex, index + 1, index) != index)
					continue;
				if (Interlocked.CompareExchange(ref failed, 0, 0) != 0)
					return;
				action(index);
			}
		}
		catch (Exception exception)
		{
			if (Interlocked.CompareExchange(ref failed, 1, 0) == 0)
				Error = exception;
		}
	}
}
