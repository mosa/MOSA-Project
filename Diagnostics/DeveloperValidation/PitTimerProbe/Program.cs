// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Kernel.BareMetal;
using Mosa.Kernel.BareMetal.x86;
using Mosa.Runtime.x86;

namespace Mosa.Tests.PitTimerProbe;

public static class Program
{
    public static void Main()
    {
        var initial = Native.In8(0x61);
        if ((initial & 3) != 0)
            Fail("PIT channel 2 busy");

        Native.Out8(0x43, 0x34);
        Native.Out8(0x40, 0xFF);
        Native.Out8(0x40, 0xFF);
        var start = ReadChannelZero();
        if (!ApStartupTimer.Delay(ApStartupTimer.TenMilliseconds))
            Fail("10ms PIT delay failed");

        var elapsed = (start - ReadChannelZero()) & 0xFFFF;
        Debug.WriteLine("PIT probe: 10ms elapsed channel 0 ticks: ", (ulong)elapsed);
        if (elapsed < 11932 || elapsed > 30000)
            Fail("10ms PIT interval outside bounds");

        start = ReadChannelZero();
        if (!ApStartupTimer.Delay(ApStartupTimer.TwoHundredMicroseconds))
            Fail("200us PIT delay failed");

        elapsed = (start - ReadChannelZero()) & 0xFFFF;
        Debug.WriteLine("PIT probe: 200us elapsed channel 0 ticks: ", (ulong)elapsed);
        if (elapsed < 239 || elapsed > 10000)
            Fail("200us PIT interval outside bounds");

        start = ReadChannelZero();
        if (!ApStartupTimer.Start(ApStartupTimer.FiftyMilliseconds))
            Fail("50ms PIT delay failed to start");

        var previous = start;
        var total = 0u;
        var finished = false;
        for (var attempt = 0u; attempt < ApStartupTimer.PollLimit; attempt++)
        {
            var current = ReadChannelZero();
            total += (uint)(previous >= current ? previous - current : previous + 65535 - current);
            previous = current;
            if (ApStartupTimer.HasElapsed())
            {
                finished = true;
                break;
            }
        }
        ApStartupTimer.Stop();
        Debug.WriteLine("PIT probe: 50ms elapsed channel 0 ticks: ", (ulong)total);
        if (!finished || total < 59660 || total > 180000)
            Fail("50ms PIT interval outside bounds");

        Native.Out8(0x61, (byte)(initial | 2));
        var busyRejected = !ApStartupTimer.Delay(ApStartupTimer.TenMilliseconds);
        Native.Out8(0x61, initial);
        if (!busyRejected)
            Fail("PIT busy check failed");

        Debug.WriteLine("PIT probe: checks passed");
        Mosa.BareMetal.TestWorld.x86.Boot.Main();
    }

    private static int ReadChannelZero()
    {
        Native.Out8(0x43, 0);
        var low = Native.In8(0x40);
        var high = Native.In8(0x40);
        return low | (high << 8);
    }

    private static void Fail(string message)
    {
        Debug.WriteLine("##FAIL## ", message);
        while (true) { }
    }
}
