// Copyright (c) MOSA Project. Licensed under the New BSD License.

namespace Mosa.Kernel.BareMetal.IPC;

public static class SystemCall
{
	/// <summary>Registers a service for the lifetime of the kernel; duplicate IDs are rejected.</summary>
	public static bool TryRegisterService(ServiceIdentification serviceID, out ServiceEndpoint endpoint)
	{
		var queue = new MessageQueue(string.Empty, serviceID);
		if (!ServiceQueueRegistry.TryRegister(queue))
		{
			endpoint = null;
			return false;
		}
		endpoint = new ServiceEndpoint(queue);
		return true;
	}

	/// <summary>Returns null for an unregistered service or a null response; use TrySend to distinguish them.</summary>
	public static object Send(ServiceIdentification serviceID, object data)
	{
		TrySend(serviceID, data, out var response);
		return response;
	}

	/// <summary>Returns false if the service is not registered, otherwise waits for its response.</summary>
	public static bool TrySend(ServiceIdentification serviceID, object data, out object response)
	{
		var messageQueue = ServiceQueueRegistry.Find(serviceID);
		if (messageQueue == null)
		{
			response = null;
			return false;
		}

		var request = Scheduler.BeginSystemCall();
		var message = new Message(data, Scheduler.GetCurrentThread(), request);
		messageQueue.Add(message);
		response = Scheduler.WaitSystemCall(request);
		return true;
	}
}
