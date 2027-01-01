// Copyright (c) MOSA Project. Licensed under the New BSD License.

namespace Mosa.Utility.Lab;

// One run on one device (spec 10). Created in the RUNNING state
// with its record on disk before the device is powered; finished
// exactly once, by FinishRun in the host, whatever the exit path.
public sealed class Run
{
	public string Id { get; init; }

	public Device Device { get; init; }

	public Session Owner { get; init; }

	public string Token { get; init; }

	public string Folder { get; init; }

	public DateTimeOffset Started { get; init; }

	public DeviceImage Image { get; init; }

	public int TimeoutSeconds { get; init; } = 120;

	public SerialLogValidation Checks { get; set; }

	public string ChecksName { get; set; }

	public string Stage { get; set; } = "staged";

	// Physical runs have no child process to exit: they end by
	// timeout, abort, a guest shutdown request, or - when every
	// check is a contains check and the captured serial already
	// satisfies them all - an early pass (see LabHost.RouteSerial).
	public bool Physical { get; set; }

	public bool EarlyPass { get; set; }

	public bool ChecksAllContains { get; set; }

	public System.IO.FileStream SerialLogStream { get; set; }

	public System.IO.MemoryStream SerialBuffer { get; } = new System.IO.MemoryStream();

	public bool TimedOut { get; set; }

	public bool Aborted { get; set; }

	public bool GuestShutdown { get; set; }

	public bool GuestShutdownAcknowledged { get; set; }

	internal bool ShutdownRequested { get; set; }

	internal bool PowerOffManaged { get; set; }

	internal string ShutdownReply { get; set; } = "";

	internal Task FinishTask { get; set; }

	public long SerialBytes { get; set; }

	public int? ExitCode { get; set; }

	public bool Finished { get; set; }
}
