// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Net;
using System.Net.Sockets;
using System.Threading.Channels;
using Mosa.Tool.Lab;
using Xunit;

namespace Mosa.Utility.Lab.xUnit;

public class ConnectConsoleTests
{
	private sealed class Input : TextReader
	{
		private readonly Channel<string> lines = System.Threading.Channels.Channel.CreateUnbounded<string>();

		public void Send(string value) => Assert.True(lines.Writer.TryWrite(value));

		public override async ValueTask<string> ReadLineAsync(CancellationToken cancellationToken)
			=> await lines.Reader.ReadAsync(cancellationToken);
	}

	private sealed class Output : StringWriter
	{
		public override string ToString()
		{
			lock (GetStringBuilder())
				return base.ToString();
		}

		public override void Write(string value)
		{
			lock (GetStringBuilder())
				base.Write(value);
		}

		public override void WriteLine(string value)
		{
			lock (GetStringBuilder())
				base.WriteLine(value);
		}
	}

	private static async Task WaitFor(Func<bool> predicate)
	{
		var deadline = DateTime.UtcNow.AddSeconds(5);

		while (!predicate())
		{
			if (DateTime.UtcNow >= deadline)
				throw new TimeoutException("Timed out waiting for console state.");

			await Task.Delay(20);
		}
	}

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public void SpawnedConsoleArgumentsReflectLabMode(bool automated)
	{
		var start = ConsoleLauncher.CreateStartInfo("Mosa.Tool.Lab.exe", null, "127.0.0.2", 4321, automated);
		var expected = new List<string> { "connect", "-host", "127.0.0.2", "-port", "4321" };

		if (automated)
			expected.Add("-exit-on-disconnect");

		Assert.Equal(expected, start.ArgumentList);
		Assert.True(start.UseShellExecute);
	}

	[Fact]
	public async Task ExitOnDisconnectEndsEvenWhenInputIsBlocked()
	{
		var listener = new TcpListener(IPAddress.Loopback, 0);
		listener.Start();

		try
		{
			var port = ((IPEndPoint)listener.LocalEndpoint).Port;
			var input = new Input();
			var output = new Output();
			using var console = new InteractiveConnection("127.0.0.1", port, true, input, output, value => value, _ => true, () => null, TimeSpan.FromMilliseconds(50));
			var running = console.RunAsync();
			using var socket = await listener.AcceptTcpClientAsync().WaitAsync(TimeSpan.FromSeconds(5));
			await socket.GetStream().WriteAsync(System.Text.Encoding.UTF8.GetBytes("* lab ready\n"));
			await WaitFor(() => output.ToString().Contains("(connected)"));
			socket.Dispose();
			Assert.Equal(1, await running.WaitAsync(TimeSpan.FromSeconds(5)));
			Assert.Contains("connection dropped", output.ToString());
		}
		finally
		{
			listener.Stop();
		}
	}

	[Theory]
	[InlineData("connect")]
	[InlineData("-console")]
	public async Task ExitOnDisconnectSwitchWorksThroughTheExecutable(string mode)
	{
		var listener = new TcpListener(IPAddress.Loopback, 0);
		listener.Start();
		var port = ((IPEndPoint)listener.LocalEndpoint).Port;
		var start = new System.Diagnostics.ProcessStartInfo("dotnet") { UseShellExecute = false, RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true, CreateNoWindow = true };
		start.ArgumentList.Add(typeof(InteractiveConnection).Assembly.Location);
		start.ArgumentList.Add(mode);
		start.ArgumentList.Add("-host");
		start.ArgumentList.Add("127.0.0.1");
		start.ArgumentList.Add("-port");
		start.ArgumentList.Add(port.ToString(System.Globalization.CultureInfo.InvariantCulture));
		start.ArgumentList.Add("-exit-on-disconnect");
		using var process = System.Diagnostics.Process.Start(start);

		try
		{
			Assert.NotNull(process);
			using (var socket = await listener.AcceptTcpClientAsync().WaitAsync(TimeSpan.FromSeconds(10)))
			using (var writer = new StreamWriter(socket.GetStream()) { AutoFlush = true })
			{
				await writer.WriteLineAsync("* lab ready");
				await Task.Delay(100);
			}

			await process.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(10));
			Assert.Equal(1, process.ExitCode);
			Assert.Contains("connection dropped", await process.StandardOutput.ReadToEndAsync());
		}
		finally
		{
			listener.Stop();

			if (process != null && !process.HasExited)
				process.Kill(true);
		}
	}

	[Fact]
	public async Task ReconnectRestoresSelectionWithoutQueuingOutageCommands()
	{
		var listener = new TcpListener(IPAddress.Loopback, 0);
		listener.Start();
		var port = ((IPEndPoint)listener.LocalEndpoint).Port;
		var input = new Input();
		var output = new Output();
		string selected = null;

		using var console = new InteractiveConnection("127.0.0.1", port, false, input, output, value => value,
			line => { if (line == "OK selected=vm") selected = "vm"; return true; }, () => selected, TimeSpan.FromMilliseconds(50));
		var running = console.RunAsync();

		try
		{
			using (var first = await listener.AcceptTcpClientAsync().WaitAsync(TimeSpan.FromSeconds(5)))
			{
				var firstReader = new StreamReader(first.GetStream());
				var firstWriter = new StreamWriter(first.GetStream()) { AutoFlush = true };
				await firstWriter.WriteLineAsync("* lab ready");
				input.Send("select vm");
				Assert.Equal("select vm", await firstReader.ReadLineAsync().WaitAsync(TimeSpan.FromSeconds(5)));
				await firstWriter.WriteLineAsync("OK selected=vm");
				await WaitFor(() => selected == "vm");
				listener.Stop();
			}

			await WaitFor(() => output.ToString().Contains("connection dropped"));
			input.Send("power on");
			await WaitFor(() => output.ToString().Contains("command not sent"));

			listener = new TcpListener(IPAddress.Loopback, port);
			listener.Start();
			using var second = await listener.AcceptTcpClientAsync().WaitAsync(TimeSpan.FromSeconds(5));
			var reader = new StreamReader(second.GetStream());
			var writer = new StreamWriter(second.GetStream()) { AutoFlush = true };
			await writer.WriteLineAsync("* lab ready");
			Assert.Equal("select vm", await reader.ReadLineAsync().WaitAsync(TimeSpan.FromSeconds(5)));
			await writer.WriteLineAsync("OK selected=vm");
			input.Send("status");
			Assert.Equal("status", await reader.ReadLineAsync().WaitAsync(TimeSpan.FromSeconds(5)));
			Assert.Contains("new session", output.ToString());
			input.Send("q");
			Assert.Equal(0, await running.WaitAsync(TimeSpan.FromSeconds(5)));
		}
		finally
		{
			listener.Stop();
		}
	}
}
