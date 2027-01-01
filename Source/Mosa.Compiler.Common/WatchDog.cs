// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Diagnostics;

namespace Mosa.Compiler.Common
{
	public class WatchDog
	{
		private Stopwatch watch = new Stopwatch();

		public long TimeOutMilliseconds = 0;

		public bool IsTimedOut => IsTimedOutAfter(TimeOutMilliseconds);

		public bool IsTimedOutAfter(long milliseconds) => watch.ElapsedMilliseconds > milliseconds;

		public WatchDog(long timeOutMilliseconds)
		{
			TimeOutMilliseconds = timeOutMilliseconds;
			watch.Start();
		}

		public void Restart()
		{
			watch.Restart();
		}
	}
}
