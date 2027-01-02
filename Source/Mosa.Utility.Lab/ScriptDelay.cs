// Copyright (c) MOSA Project. Licensed under the New BSD License.

namespace Mosa.Utility.Lab;

internal static class ScriptDelay
{
	private static readonly TimeSpan KeepaliveInterval = TimeSpan.FromSeconds(50);

	public static bool TryParse(string text, out TimeSpan duration)
	{
		duration = TimeSpan.Zero;

		if (string.IsNullOrEmpty(text))
			return false;

		long seconds = 0;
		var position = 0;

		try
		{
			while (position < text.Length)
			{
				var start = position;
				long number = 0;

				while (position < text.Length && char.IsAsciiDigit(text[position]))
				{
					number = checked(number * 10 + text[position] - '0');
					position++;
				}

				if (position == start)
					return false;

				if (position == text.Length)
				{
					if (start != 0)
						return false;

					seconds = number;
					break;
				}

				var multiplier = text[position++] switch { 's' => 1L, 'm' => 60L, 'h' => 3600L, _ => 0L };

				if (multiplier == 0)
					return false;

				seconds = checked(seconds + checked(number * multiplier));
			}

			duration = TimeSpan.FromTicks(checked(seconds * TimeSpan.TicksPerSecond));
			return true;
		}
		catch (OverflowException)
		{
			return false;
		}
	}

	// The keepalive is a lightweight read that detects a lost connection during long delays.
	public static void Wait(TimeSpan duration, Action<TimeSpan> sleep, Action keepalive)
	{
		if (duration <= TimeSpan.FromMinutes(1))
		{
			sleep(duration);
			return;
		}

		while (duration > KeepaliveInterval)
		{
			sleep(KeepaliveInterval);
			keepalive();
			duration -= KeepaliveInterval;
		}

		if (duration > TimeSpan.Zero)
			sleep(duration);
	}
}
