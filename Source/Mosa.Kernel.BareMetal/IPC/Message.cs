// Copyright (c) MOSA Project. Licensed under the New BSD License.

namespace Mosa.Kernel.BareMetal.IPC;

/// <summary>A service request and the token used to complete its synchronous call.</summary>
public sealed class Message
{
	public readonly object Data;
	internal readonly uint Sequence;
	internal readonly Thread Thread;
	public readonly SystemCallRequest Request;

	internal Message(object requestData, Thread thread = null, SystemCallRequest request = null)
	{
		Data = requestData;
		Request = request;

		if (thread != null)
		{
			Thread = thread;
			Sequence = ++thread.Sequence;
		}
		else
		{
			Sequence = 0;
		}
	}
}
