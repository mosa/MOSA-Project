// Copyright (c) MOSA Project. Licensed under the New BSD License.

namespace Mosa.Utility.Lab;

// The lab's log: <home>/lab.log on disk, recreated at each startup,
// plus an in-memory tail that the protocol's log command serves. One
// writer lock; every line is timestamped. Auto-prune and
// reconciliation events are written here first (never silent).
public sealed class LabLog : IDisposable
{
	private const int TailCapacity = 1000;

	private readonly StreamWriter writer;
	private readonly Queue<string> tail = new Queue<string>();
	private readonly object gate = new object();

	private bool disposed;

	public LabLog(string path)
	{
		Path = path;
		writer = new StreamWriter(new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.Read)) { AutoFlush = true };
	}

	public string Path { get; }

	public void Write(string scope, string message)
	{
		var line = $"{DateTimeOffset.Now:yyyy-MM-dd HH:mm:ss.fff} [{scope}] {message}";

		lock (gate)
		{
			writer.WriteLine(line);

			tail.Enqueue(line);

			while (tail.Count > TailCapacity)
				tail.Dequeue();
		}
	}

	public IReadOnlyList<string> Tail(int lines)
	{
		lock (gate)
		{
			var all = tail.ToArray();

			return lines >= all.Length ? all : all[^lines..];
		}
	}

	public void Dispose()
	{
		if (disposed)
			return;

		disposed = true;
		writer.Dispose();
	}
}
