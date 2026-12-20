// Copyright (c) MOSA Project. Licensed under the New BSD License.

namespace System.Threading;

public class SynchronizationLockException : Exception
{
	public SynchronizationLockException()
		: this("The calling thread does not own the monitor.")
	{ }

	public SynchronizationLockException(string message)
		: base(message)
	{ }
}
