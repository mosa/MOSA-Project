// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Collections.Generic;

namespace Mosa.Kernel.BareMetal.IPC;

internal static class ServiceQueueRegistry
{
	private static readonly List<MessageQueue> Queues = new();

	public static bool TryRegister(MessageQueue queue)
	{
		lock (Queues)
		{
			foreach (var registered in Queues)
			{
				if (registered.ServiceID.ID == queue.ServiceID.ID)
					return false;
			}
			Queues.Add(queue);
			return true;
		}
	}

	public static bool TryUnregister(MessageQueue queue, out SystemCallRequest[] requests)
	{
		lock (Queues)
		{
			for (var index = 0; index < Queues.Count; index++)
			{
				if (Queues[index] == queue)
				{
					Queues.RemoveAt(index);
					requests = queue.Close();
					return true;
				}
			}
			requests = null;
			return false;
		}
	}

	public static MessageQueue Find(ServiceIdentification serviceID)
	{
		lock (Queues)
		{
			foreach (var queue in Queues)
			{
				if (queue.ServiceID.ID == serviceID.ID)
					return queue;
			}

			return null;
		}
	}
}
