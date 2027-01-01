// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Text;

namespace Mosa.Utility.Lab;

// Startup reconciliation (spec 16): a lab that died without
// tearing down leaves its instance record and, possibly, its
// QEMU children behind. The next lab on the home cleans up -
// but a process is shut down only when several signals agree
// it is the lab's own orphan:
//
//   1. the recorded PID is alive;
//   2. the process's start time matches the recorded one
//      (a bare PID match proves nothing - PIDs are reused);
//   3. the child's pidfile lives inside this home and names
//      this PID (the pidfile is QEMU's own writing);
//   4. the process's command line carries the lab's markers:
//      mosa-lab-<the dead instance's ID> in -name, and paths
//      inside this home. (On platforms without a readable
//      command line, signals 1-3 carry it.)
//
// One signal from the original design is absent on purpose:
// "the QMP socket answers". The lab's QMP is a connection the
// QEMU made TO the lab; when the lab died, that channel died
// with it, so a genuine orphan's QMP can never answer - the
// command-line instance marker is the stronger proof anyway.
// Shutdown is QMP quit when a channel somehow answers, else
// SIGTERM, and a kill only for a child that ignores both.
// Any doubt at any signal: the process is left alone and the
// doubt is logged. Run records the dead lab left in RUNNING
// are closed as ABORTED.
internal static class Reconciler
{
	public static void Reconcile(LabHome home, InstanceRecord previous, LabLog log)
	{
		foreach (var child in previous.Children)
			ReconcileChild(home, previous, child, log);

		CloseStaleRuns(home, log);
	}

	private static void ReconcileChild(LabHome home, InstanceRecord previous, InstanceRecord.ChildEntry child, LabLog log)
	{
		Process process = null;

		try
		{
			process = Process.GetProcessById(child.Pid);
		}
		catch (ArgumentException)
		{
			// Not running at all: nothing to reconcile.
		}

		if (process == null || process.HasExited)
		{
			process?.WaitForExit(5000); // Let a dying child release its files.
			log.Write("reconcile", $"device {child.Device}: recorded child pid {child.Pid} is already gone.");
			return;
		}

		if (Math.Abs((process.StartTime - child.Started.LocalDateTime).TotalSeconds) > 2)
		{
			log.Write("reconcile", $"device {child.Device}: pid {child.Pid} is alive but its start time does not match the record - a reused PID; left alone.");
			return;
		}

		if (child.PidFile == null || !child.PidFile.StartsWith(home.Root)
			|| !File.Exists(child.PidFile)
			|| !int.TryParse(File.ReadAllText(child.PidFile).Trim(), out var pidfilePid)
			|| pidfilePid != child.Pid)
		{
			log.Write("reconcile", $"device {child.Device}: pid {child.Pid} matches, but its pidfile inside this home does not name it - left alone.");
			return;
		}

		var commandLine = ReadCommandLine(child.Pid);

		if (commandLine != null
			&& !(commandLine.Contains($"mosa-lab-{previous.InstanceId}-") && commandLine.Contains(home.Root)))
		{
			log.Write("reconcile", $"device {child.Device}: pid {child.Pid} matches, but its command line does not carry this home's lab markers - left alone.");
			return;
		}

		log.Write("reconcile", $"device {child.Device}: orphaned QEMU (pid {child.Pid}) identified by all signals; shutting it down.");

		if (child.QmpSocket != null && TryQmpQuit(child.QmpSocket))
		{
			// A QMP channel answered after all (a topology
			// where QEMU serves it): the quit is already sent.
		}
		else if (!OperatingSystem.IsWindows())
		{
			KillUnix(child.Pid, 15);
		}

		if (!process.WaitForExit(2000))
		{
			process.Kill(true);
			process.WaitForExit(5000);
			log.Write("reconcile", $"device {child.Device}: pid {child.Pid} ignored the shutdown and was killed.");
		}
	}

	private static string ReadCommandLine(int pid)
	{
		try
		{
			var path = $"/proc/{pid}/cmdline";

			return File.Exists(path) ? File.ReadAllText(path) : null;
		}
		catch (Exception)
		{
			return null;
		}
	}

	private static void KillUnix(int pid, int sig)
	{
		try
		{
			NativeMethods.kill(pid, sig);
		}
		catch (Exception)
		{
			// The WaitForExit/kill path remains as the fallback.
		}
	}

	// One QMP conversation: greeting, capabilities, quit.
	private static bool TryQmpQuit(string endpoint)
	{
		try
		{
			using var stream = Connect(endpoint);
			stream.ReadTimeout = 1500;
			stream.WriteTimeout = 1500;
			using var reader = new StreamReader(stream, Encoding.ASCII, false, 4096, leaveOpen: true);
			var greeting = reader.ReadLine();

			if (greeting == null || !greeting.Contains("\"QMP\""))
				return false;

			WriteLine(stream, "{\"execute\": \"qmp_capabilities\"}");
			if (reader.ReadLine() == null)
				return false;

			WriteLine(stream, "{\"execute\": \"quit\"}");
			return true;
		}
		catch (Exception)
		{
			return false;
		}
	}

	private static NetworkStream Connect(string endpoint)
	{
		if (endpoint.StartsWith("tcp:"))
		{
			var address = endpoint[4..];
			var split = address.LastIndexOf(':');
			var client = new TcpClient();
			client.Connect(IPAddress.Parse(address[..split]), int.Parse(address[(split + 1)..]));
			return client.GetStream();
		}

		// A path: a unix domain socket (the non-Windows form).
		var socket = new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);
		socket.Connect(new UnixDomainSocketEndPoint(endpoint));
		return new NetworkStream(socket, true);
	}

	private static void WriteLine(Stream stream, string line)
	{
		var bytes = Encoding.ASCII.GetBytes(line + "\n");
		stream.Write(bytes, 0, bytes.Length);
	}

	private static void CloseStaleRuns(LabHome home, LabLog log)
	{
		foreach (var folder in home.ScanDeviceFolders())
		{
			var runs = Path.Combine(folder, "runs");

			if (!Directory.Exists(runs))
				continue;

			foreach (var runFolder in Directory.EnumerateDirectories(runs))
			{
				var recordPath = Path.Combine(runFolder, "run.txt");

				if (!File.Exists(recordPath))
					continue;

				var text = File.ReadAllText(recordPath);

				if (!text.Contains("state=RUNNING"))
					continue;

				var closed = text.Replace("state=RUNNING", "result=ABORTED")
					+ $"finished={DateTimeOffset.Now:O}\n"
					+ "detail=lab died before the run finished\n";
				File.WriteAllText(recordPath, closed);
				log.Write("reconcile", $"run record {Path.GetFileName(runFolder)} closed as ABORTED (the previous lab died mid-run).");
			}
		}
	}
}

internal static class NativeMethods
{
	// SIGTERM for a reconciled orphan: QEMU exits gracefully
	// on it, which a hard kill does not allow.
	[System.Runtime.InteropServices.DllImport("libc", SetLastError = true)]
	public static extern int kill(int pid, int sig);
}
