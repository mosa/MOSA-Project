// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Kernel.BareMetal.Benchmark;
using Xunit;

namespace Mosa.Kernel.BareMetal.xUnit;

public class BenchmarkTests
{
	[Theory]
	[InlineData(0)]
	[InlineData(1)]
	[InlineData(2)]
	[InlineData(3)]
	[InlineData(4)]
	public void StandardWorkloadsHaveStableChecksums(int benchmark)
	{
		var workloads = new BenchmarkWorkloads();
		var expected = BenchmarkWorkloads.GetExpectedChecksum(benchmark);
		Assert.Equal(expected, workloads.Execute(benchmark));
		Assert.Equal(expected, workloads.Execute(benchmark));
	}

	[Theory]
	[InlineData(0, 0)]
	[InlineData(1, 1)]
	[InlineData(2, 1)]
	[InlineData(10, 55)]
	public void FibonacciHasKnownValues(int number, int expected)
	{
		Assert.Equal(expected, BenchmarkWorkloads.Fib(number));
	}

	[Fact]
	public void BuffersAreResetBetweenDifferentSizes()
	{
		var workloads = new BenchmarkWorkloads();
		Assert.Equal(41538u, workloads.Sieve(500000));
		Assert.Equal(0u, workloads.Sieve(1));
		Assert.Equal(4u, workloads.Sieve(10));
		Assert.Equal(41538u, workloads.Sieve(500000));
		Assert.Equal(520224768u, workloads.MatMul(64));
		Assert.Equal(4u, workloads.MatMul(2));
		Assert.Equal(0u, workloads.MatMul(1));
		Assert.Equal(520224768u, workloads.MatMul(64));
	}

	[Fact]
	public void CrcMatchesIndependentBitwiseReference()
	{
		var crc = uint.MaxValue;
		for (var append = 0; append < 4; append++)
		{
			for (var i = 0; i < 65536; i++)
			{
				crc ^= (byte)i;
				for (var bit = 0; bit < 8; bit++)
					crc = (crc >> 1) ^ ((crc & 1) == 0 ? 0u : 0xEDB88320u);
			}
		}
		var workloads = new BenchmarkWorkloads();
		Assert.Equal(~crc, workloads.Crc32(65536, 4));
		Assert.Equal(0u, workloads.Crc32(0, 1));
	}

	[Fact]
	public void RunnerReportsSamplesAndHandlesClockWrap()
	{
		var lines = new List<string>();
		var clock = uint.MaxValue - 1;
		BenchmarkRunner.RunAll(() => unchecked(clock++), lines.Add, 1, 3, 1);

		Assert.Equal("M1 I bench config warmups=1 samples=3 minimum_ticks=1", lines[0]);
		Assert.Equal(15, lines.Count(line => line.StartsWith("M1 I bench sample ")));
		Assert.Equal(5, lines.Count(line => line.StartsWith("M1 I bench summary ")));
		Assert.Contains("M1 I bench sample name=\"fib(27)\" sample=0 ops=1 ticks=1 checksum=196418", lines);
		Assert.Contains("M1 I bench sample name=\"mandel(128,96,64)\" sample=0 ops=1 ticks=1 checksum=424823747", lines);
		Assert.Contains("M1 I bench summary name=\"fib(27)\" ops=1 min=1 max=1 total=3 samples=3 unit=ticks", lines);
		Assert.Equal("M1 I bench completed result=pass", lines[^1]);
	}

	[Fact]
	public void RunnerCalibratesAndConsumesEveryResult()
	{
		var lines = new List<string>();
		var reads = 0;
		var clock = 0u;
		uint ReadTicks()
		{
			reads++;
			if (reads % 2 == 0 && reads >= 4)
				clock += 2;
			return clock;
		}
		BenchmarkRunner.RunAll(ReadTicks, lines.Add, 1, 1, 2);

		Assert.Contains("M1 I bench sample name=\"fib(27)\" sample=0 ops=2 ticks=2 checksum=392836", lines);
		Assert.Equal("M1 I bench completed result=pass", lines[^1]);
	}

	[Fact]
	public void StalledClockNeverReportsSuccess()
	{
		var lines = new List<string>();
		var error = Assert.Throws<InvalidOperationException>(() => BenchmarkRunner.RunAll(() => 0, lines.Add, 1, 1, 1));
		Assert.Contains("clock stalled", error.Message);
		Assert.DoesNotContain("M1 I bench completed result=pass", lines);
	}

	[Fact]
	public void ZeroDurationSampleNeverReportsSuccess()
	{
		var lines = new List<string>();
		var reads = 0;
		var error = Assert.Throws<InvalidOperationException>(() => BenchmarkRunner.RunAll(() => reads++ == 0 ? 0u : 1u, lines.Add, 1, 1, 1));
		Assert.Contains("zero elapsed ticks", error.Message);
		Assert.DoesNotContain("M1 I bench completed result=pass", lines);
	}

	[Fact]
	public void BootDoesNothingWhenOutputIsDisabled()
	{
		var reads = 0;
		var lines = new List<string>();
		BenchmarkBoot.Run(false, 3579545, 0xFFFFFF, () => { reads++; return 0; }, lines.Add);
		Assert.Equal(0, reads);
		Assert.Empty(lines);
	}

	[Fact]
	public void BootReportsUnavailableTimerWithoutReadingIt()
	{
		var lines = new List<string>();
		BenchmarkBoot.Run(true, 0, 0, () => throw new InvalidOperationException(), lines.Add);
		Assert.Equal(new[] { "M1 W bench skipped reason=performance_timer_unavailable" }, lines);
	}

	[Fact]
	public void BootRunsAndReturnsWhenOutputIsEnabled()
	{
		var lines = new List<string>();
		var counter = 0xFFFFFEu;
		BenchmarkBoot.Run(true, 10, 0xFFFFFF, () => counter++ & 0xFFFFFF, lines.Add);

		Assert.Equal("M1 I bench clock hz=10 mask=16777215", lines[0]);
		Assert.Equal(25, lines.Count(line => line.StartsWith("M1 I bench sample ")));
		Assert.Equal("M1 I bench completed result=pass", lines[^1]);
	}

	[Fact]
	public void BootRejectsStalledTimer()
	{
		var lines = new List<string>();
		Assert.Throws<InvalidOperationException>(() => BenchmarkBoot.Run(true, 10, 0xFFFFFF, () => 0, lines.Add));
		Assert.Empty(lines);
	}

	[Fact]
	public void AcpiHeaderUsesSpecifiedFieldWidths()
	{
		Mosa.Runtime.Pointer.Memory = new byte[36];
		var address = new Mosa.Runtime.Pointer(0);
		address.Store32(0, 0x50434146);
		address.Store32(4, 244);
		Mosa.Runtime.Pointer.Memory[8] = 2;
		Mosa.Runtime.Pointer.Memory[9] = 0xA5;
		for (var i = 0; i < 14; i++)
			Mosa.Runtime.Pointer.Memory[10 + i] = (byte)(0x10 + i);
		address.Store32(24, 0x11223344);
		address.Store32(28, 0x55667788);
		address.Store32(32, 0x99AABBCC);
		var header = new Mosa.DeviceDriver.ACPI.ACPISDTHeader(address);
		Assert.Equal(36u, Mosa.DeviceDriver.ACPI.ACPISDTHeader.Size);
		Assert.Equal(0x50434146u, header.Signature);
		Assert.Equal(244u, header.Length);
		Assert.Equal(2, header.Revision);
		Assert.Equal(0xA5, header.Checksum);
		Assert.Equal(0x15, header.GetOEMID(5));
		Assert.Equal(0x1D, header.GetOEMTableID(7));
		Assert.Equal(0x11223344u, header.OEMRevision);
		Assert.Equal(0x55667788u, header.CreatorID);
		Assert.Equal(0x99AABBCCu, header.CreatorRevision);
	}

	[Fact]
	public void InvalidConfigurationAndSizesAreRejected()
	{
		var workloads = new BenchmarkWorkloads();
		Assert.Throws<ArgumentOutOfRangeException>(() => workloads.Execute(5));
		Assert.Throws<ArgumentOutOfRangeException>(() => BenchmarkWorkloads.Fib(-1));
		Assert.Throws<ArgumentOutOfRangeException>(() => workloads.Sieve(500001));
		Assert.Throws<ArgumentOutOfRangeException>(() => workloads.MatMul(65));
		Assert.Throws<ArgumentOutOfRangeException>(() => BenchmarkWorkloads.Mandel(7, 96, 64));
		Assert.Throws<ArgumentOutOfRangeException>(() => BenchmarkWorkloads.Mandel(128, 0, 64));
		Assert.Throws<ArgumentOutOfRangeException>(() => BenchmarkWorkloads.Mandel(128, 96, 0));
		Assert.Throws<ArgumentOutOfRangeException>(() => workloads.Crc32(65537, 4));
		Assert.Throws<ArgumentOutOfRangeException>(() => workloads.Crc32(65536, 0));
		Assert.Throws<ArgumentOutOfRangeException>(() => BenchmarkRunner.RunAll(() => 0, _ => { }, 0));
		Assert.Throws<ArgumentOutOfRangeException>(() => BenchmarkRunner.RunAll(() => 0, _ => { }, 1, 0));
		Assert.Throws<ArgumentOutOfRangeException>(() => BenchmarkRunner.RunAll(() => 0, _ => { }, 1, 1, 0));
	}
}
