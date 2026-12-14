// Copyright (c) MOSA Project. Licensed under the New BSD License.

namespace Mosa.UnitTests.Other;

public static class LockTests
{
	[MosaUnitTest]
	public static bool Test1()
	{
		var o = new object();

		lock (o)
		{
		}

		return true;
	}

	[MosaUnitTest]
	public static bool Test2()
	{
		var o = new object();

		lock (o)
		{
			return false;
		}

#pragma warning disable CS0162 // Unreachable code detected
		return true;
#pragma warning restore CS0162 // Unreachable code detected
	}

	[MosaUnitTest]
	public static bool MonitorEnterExitPreservesObject()
	{
		var value = new LockTarget { Value = 123 };
		var type = value.GetType();

		System.Threading.Monitor.Enter(value);
		value.Value++;
		System.Threading.Monitor.Exit(value);

		System.Threading.Monitor.Enter(value);
		value.Value++;
		System.Threading.Monitor.Exit(value);

		return value.Value == 125 && value.GetType() == type;
	}

	[MosaUnitTest]
	public static bool ReliableEnterSetsFlagAndReleases()
	{
		var value = new LockTarget { Value = 321 };
		var lockTaken = false;

		System.Threading.Monitor.Enter(value, ref lockTaken);
		if (!lockTaken)
			return false;
		System.Threading.Monitor.Exit(value);

		lockTaken = false;
		System.Threading.Monitor.Enter(value, ref lockTaken);
		System.Threading.Monitor.Exit(value);

		return lockTaken && value.Value == 321;
	}

	[MosaUnitTest]
	public static bool LockReleasedOnException()
	{
		var value = new LockTarget();
		try
		{
			lock (value)
			{
				value.Value = 42;
				throw new System.InvalidOperationException();
			}
		}
		catch (System.InvalidOperationException)
		{
		}

		lock (value)
		{
			return value.Value == 42;
		}
	}

	private sealed class LockTarget
	{
		public int Value;
	}
}
