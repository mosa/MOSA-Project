// Copyright (c) MOSA Project. Licensed under the New BSD License.

namespace Mosa.Kernel.BareMetal.IPC;

/// <summary>A registered service's non-blocking request receiver.</summary>
public sealed class ServiceEndpoint
{
	private readonly MessageQueue queue;

	internal ServiceEndpoint(MessageQueue queue)
	{
		this.queue = queue;
	}

	/// <summary>Removes the next request, or returns false when the queue is empty.</summary>
	public bool TryReceive(out Message message)
	{
		message = queue.Pop();
		return message != null;
	}
}
