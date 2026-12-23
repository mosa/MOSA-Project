// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Collections.Generic;

namespace Mosa.Kernel.BareMetal.Messaging;

internal class MessageQueue
{
	public readonly string Name;

	public readonly ServiceIdentification ServiceIdentification;

	public readonly Thread Thread;

	private readonly Queue<Message> Queue = new();
	private readonly object sync = new();

	public MessageQueue(string name, ServiceIdentification serviceIdentification, Thread thread)
	{
		Name = name;
		ServiceIdentification = serviceIdentification;
		Thread = thread;
	}

	public void Add(Message message)
	{
		lock (sync)
		{
			Queue.Enqueue(message);
		}
	}

	//public Message Pop()
	//{
	//	lock (this)
	//	{
	//		if (Queue.Count == 0)
	//			return null;

	//		return Queue.Dequeue();
	//	}
	//}
}
