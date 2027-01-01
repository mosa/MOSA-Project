// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Collections.Generic;

namespace Mosa.Kernel.BareMetal.IPC;

internal class MessageQueue
{
	public string Name { get; private set; }

	public ServiceIdentification ServiceID { get; private set; }

	private readonly Queue<Message> Queue = new();
	private readonly List<SystemCallRequest> pending = new();
	private readonly object sync = new();
	private bool closed;

	public MessageQueue(string name, ServiceIdentification serviceID)
	{
		Name = name;
		ServiceID = serviceID;
	}

	public bool TryAdd(Message message)
	{
		lock (sync)
		{
			if (closed)
				return false;
			if (message.Request != null)
			{
				message.Request.ServiceQueue = this;
				pending.Add(message.Request);
			}
			Queue.Enqueue(message);
			return true;
		}
	}

	internal void Complete(SystemCallRequest request)
	{
		lock (sync)
		{
			for (var index = 0; index < pending.Count; index++)
			{
				if (pending[index] == request)
				{
					pending.RemoveAt(index);
					break;
				}
			}
		}
	}

	internal SystemCallRequest[] Close()
	{
		lock (sync)
		{
			closed = true;
			var requests = new SystemCallRequest[pending.Count];
			for (var index = 0; index < requests.Length; index++)
				requests[index] = pending[index];
			while (pending.Count != 0)
				pending.RemoveAt(pending.Count - 1);
			while (Queue.Count != 0)
				Queue.Dequeue();
			return requests;
		}
	}

	public Message Pop()
	{
		lock (sync)
		{
			if (Queue.Count == 0)
				return null;

			return Queue.Dequeue();
		}
	}
}
