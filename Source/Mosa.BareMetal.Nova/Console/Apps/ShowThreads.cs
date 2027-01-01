// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Threading;
using Mosa.Kernel.BareMetal;

namespace Mosa.BareMetal.Nova.Console.Apps;

public class ShowThreads : IApp
{
	public string Name => "ShowThreads";
	public string Description => "Shows active scheduler threads.";

	public void Execute() => Execute(new ReportOutput());

	public void Execute(ReportOutput output)
	{
		var threads = new ThreadSnapshot[(int)Scheduler.ThreadSlotCount];
		var count = Scheduler.CaptureActiveThreads(threads);
		output.WriteLine("Active threads: " + count + " (transient observations)");
		output.WriteLine("Slot  ID  CPU  State  Ticks  Name");
		for (var index = 0; index < count; index++)
		{
			var thread = threads[index];
			output.WriteLine(thread.Index + "  " + thread.ID + "  " +
				(thread.ProcessorIndex < 0 ? "-" : thread.ProcessorIndex.ToString()) + "  " +
				StatusName(thread.Status) + "  " + thread.Ticks + "  " + TaskManagerThreadName(thread.Name));
		}
	}

	private static string TaskManagerThreadName(string name) => string.IsNullOrEmpty(name) ? "Unnamed" : name;

	internal static string StatusName(ThreadStatus status) => status switch
	{
		ThreadStatus.Running => "Running",
		ThreadStatus.Sleeping => "Sleeping",
		ThreadStatus.Terminating => "Terminating",
		_ => "Unknown"
	};
}
