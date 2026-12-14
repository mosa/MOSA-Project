// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Runtime.x86;

namespace Mosa.Kernel.BareMetal.x86;

internal static class ApStartupTimer
{
	internal const ushort TenMilliseconds = 11932;
	internal const ushort TwoHundredMicroseconds = 239;
	internal const ushort FiftyMilliseconds = 59660;
	internal const uint PollLimit = 10000000;

	private const ushort SpeakerControl = 0x61;
	private const ushort PitControl = 0x43;
	private const ushort PitChannel2 = 0x42;
	private const byte GateAndSpeaker = 3;
	private const byte TimerOutput = 0x20;

	internal static bool Start(ushort ticks)
	{
		if (ticks == 0 || (Native.In8(SpeakerControl) & GateAndSpeaker) != 0)
			return false;

		Native.Out8(PitControl, 0xB0);
		Native.Out8(PitChannel2, (byte)ticks);
		Native.Out8(PitChannel2, (byte)(ticks >> 8));
		if ((Native.In8(SpeakerControl) & TimerOutput) != 0)
			return false;

		Native.Out8(SpeakerControl, (byte)((Native.In8(SpeakerControl) & ~GateAndSpeaker) | 1));
		return true;
	}

	internal static bool HasElapsed() => (Native.In8(SpeakerControl) & TimerOutput) != 0;

	internal static void Stop() => Native.Out8(SpeakerControl, (byte)(Native.In8(SpeakerControl) & ~GateAndSpeaker));

	internal static bool Delay(ushort ticks)
	{
		if (!Start(ticks))
			return false;

		var elapsed = false;
		for (var attempt = 0u; attempt < PollLimit; attempt++)
		{
			if (HasElapsed())
			{
				elapsed = true;
				break;
			}

			Native.Pause();
		}

		Stop();
		return elapsed;
	}
}
