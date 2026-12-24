// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Net;
using System.Net.NetworkInformation;
using Mosa.Utility.HardwareServices;
using Xunit;

namespace Mosa.Utility.UnitTests.xUnit;

public class PhysicalUnitTestSessionTests
{
	private static PhysicalUnitTestOptions Options(string output, IPAddress address = null, PhysicalAddress mac = null) => new()
	{
		Address = address ?? IPAddress.Parse("192.0.2.1"),
		TargetMac = mac ?? PhysicalAddress.Parse("020102030405"),
		SerialPort = "COM3",
		IpxeFile = typeof(PhysicalUnitTestSessionTests).Assembly.Location,
		MemdiskFile = typeof(PhysicalUnitTestSessionTests).Assembly.Location,
		HardwareTool = typeof(PhysicalUnitTestSessionTests).Assembly.Location,
		TestRunner = typeof(PhysicalUnitTestSessionTests).Assembly.Location,
		OutputDirectory = output,
		TestFilter = "Example.Test"
	};

	[Fact]
	public async Task InvalidMacFailsBeforeCreatingDirectory()
	{
		var directory = Path.Combine(Path.GetTempPath(), $"mosa-physical-{Guid.NewGuid():N}");
		var options = Options(directory, mac: PhysicalAddress.Parse("FFFFFFFFFFFF"));

		await Assert.ThrowsAsync<ArgumentException>(() => PhysicalUnitTestSession.RunAsync(options, _ => { }, CancellationToken.None));
		Assert.False(Directory.Exists(directory));
	}

	[Fact]
	public async Task InvalidAddressFailsBeforeCreatingDirectory()
	{
		var directory = Path.Combine(Path.GetTempPath(), $"mosa-physical-{Guid.NewGuid():N}");
		var options = Options(directory, address: IPAddress.Loopback);

		await Assert.ThrowsAsync<ArgumentException>(() => PhysicalUnitTestSession.RunAsync(options, _ => { }, CancellationToken.None));
		Assert.False(Directory.Exists(directory));
	}

	[Fact]
	public async Task ExistingDirectoryIsNotOverwritten()
	{
		var directory = Path.Combine(Path.GetTempPath(), $"mosa-physical-{Guid.NewGuid():N}");

		Directory.CreateDirectory(directory);

		try
		{
			var marker = Path.Combine(directory, "existing");

			await File.WriteAllTextAsync(marker, "preserve");
			await Assert.ThrowsAsync<IOException>(() => PhysicalUnitTestSession.RunAsync(Options(directory), _ => { }, CancellationToken.None));
			Assert.Equal("preserve", await File.ReadAllTextAsync(marker));
		}

		finally
		{
			Directory.Delete(directory, recursive: true);
		}
	}

	[Theory]
	[InlineData(true, 0)]
	[InlineData(true, 1)]
	[InlineData(false, 0)]
	public async Task StagesAndStartsOnlyAfterImageIsReadyAndAlwaysStopsOwnedChildren(bool createImage, int runnerExitCode)
	{
		var directory = Path.Combine(Path.GetTempPath(), $"mosa-physical-{Guid.NewGuid():N}");
		var started = new List<string>();
		var stopped = new List<string>();
		var runner = new FakeChild("tests", stopped) { ExitCode = runnerExitCode };

		IPhysicalSessionChild Create(string name, string file, IEnumerable<string> arguments, Action<string> emit)
		{
			started.Add(name);
			Assert.DoesNotContain("wake", arguments);
			Assert.DoesNotContain("shelly", arguments);
			if (name == "tests" && createImage)
				File.WriteAllBytes(Path.Combine(directory, "pxe", "unit-tests.img"), [1, 2, 3]);
			if (name == "dhcp-4011") runner.Complete();
			return name == "tests" ? runner : new FakeChild(name, stopped);
		}

		try
		{
			if (createImage)
			{
				if (runnerExitCode == 0)
					await PhysicalUnitTestSession.RunAsync(Options(directory), _ => { }, CancellationToken.None, Create);
				else
					await Assert.ThrowsAsync<IOException>(() => PhysicalUnitTestSession.RunAsync(Options(directory), _ => { }, CancellationToken.None, Create));
				Assert.Equal(new[] { "serial", "tests", "tftp", "dhcp-67", "dhcp-4011" }, started);
				Assert.Equal(new[] { "dhcp-4011", "dhcp-67", "tftp", "tests", "serial" }, stopped);
				Assert.Equal(new byte[] { 1, 2, 3 }, await File.ReadAllBytesAsync(Path.Combine(directory, "pxe", "unit-tests.img")));
				Assert.Contains("initrd unit-tests.img", await File.ReadAllTextAsync(Path.Combine(directory, "pxe", "boot.ipxe")));
				Assert.Contains(runnerExitCode == 0 ? "Unit-test runner reported success" : "Unit tests failed or were incomplete", await File.ReadAllTextAsync(Path.Combine(directory, "session.log")));
			}
			else
			{
				await Assert.ThrowsAsync<IOException>(() => PhysicalUnitTestSession.RunAsync(Options(directory), _ => { }, CancellationToken.None, Create));
				Assert.Equal(new[] { "serial", "tests" }, started);
				Assert.Equal(new[] { "tests", "serial" }, stopped);
				Assert.Contains("missing or empty", await File.ReadAllTextAsync(Path.Combine(directory, "session.log")));
			}
		}

		finally
		{
			if (Directory.Exists(directory)) Directory.Delete(directory, recursive: true);
		}
	}

	[Fact]
	public async Task StartupAndCleanupFailuresBothRemainVisible()
	{
		var directory = Path.Combine(Path.GetTempPath(), $"mosa-physical-{Guid.NewGuid():N}");
		var stopped = new List<string>();

		IPhysicalSessionChild Create(string name, string file, IEnumerable<string> arguments, Action<string> emit)
		{
			if (name == "tests") throw new IOException("runner startup failed");
			return new FakeChild(name, stopped) { StopFailure = true };
		}

		try
		{
			var error = await Assert.ThrowsAsync<AggregateException>(() => PhysicalUnitTestSession.RunAsync(Options(directory), _ => { }, CancellationToken.None, Create));

			Assert.Contains(error.InnerExceptions, ex => ex.Message.Contains("runner startup failed"));
			Assert.Contains(error.InnerExceptions, ex => ex.Message.Contains("stop failed"));
			Assert.Equal(new[] { "serial" }, stopped);
		}

		finally
		{
			if (Directory.Exists(directory)) Directory.Delete(directory, recursive: true);
		}
	}

	[Fact]
	public async Task CancellationStopsStartedChildren()
	{
		var directory = Path.Combine(Path.GetTempPath(), $"mosa-physical-{Guid.NewGuid():N}");
		var stopped = new List<string>();
		using var cancellation = new CancellationTokenSource();

		IPhysicalSessionChild Create(string name, string file, IEnumerable<string> arguments, Action<string> emit)
		{
			cancellation.Cancel();
			return new FakeChild(name, stopped);
		}

		try
		{
			await Assert.ThrowsAnyAsync<OperationCanceledException>(() => PhysicalUnitTestSession.RunAsync(Options(directory), _ => { }, cancellation.Token, Create));
			Assert.Equal(new[] { "serial" }, stopped);
		}

		finally
		{
			if (Directory.Exists(directory)) Directory.Delete(directory, recursive: true);
		}
	}

	private sealed class FakeChild(string name, List<string> stopped) : IPhysicalSessionChild
	{
		private readonly TaskCompletionSource exited = new(TaskCreationOptions.RunContinuationsAsynchronously);
		public bool StopFailure { get; init; }
		public string Name => name;
		public bool HasExited => exited.Task.IsCompleted;
		public int ExitCode { get; init; }
		public Task Exited => exited.Task;
		public void Complete() => exited.TrySetResult();
		public Task WaitForAsync(string marker, TimeSpan timeout, IEnumerable<IPhysicalSessionChild> children, CancellationToken token)
		{
			token.ThrowIfCancellationRequested();
			return Task.CompletedTask;
		}

		public Task StopAsync()
		{
			stopped.Add(name);
			Complete();
			if (StopFailure) throw new IOException("stop failed");
			return Task.CompletedTask;
		}
	}
}
