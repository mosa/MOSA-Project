// Copyright (c) MOSA Project. Licensed under the New BSD License.

namespace Mosa.Utility.Lab;

// The in-process facade (spec 21): a driver in the lab's own
// process - the CI unit-test runner is the first - constructs
// a Lab, drives it through the same surface LabClient exposes,
// and disposes it for total teardown. There is no socket and
// no serialization; the session underneath is the lab's local
// (in-memory) one, and the wire protocol's error vocabulary is
// the exception contract here too.
public sealed class Lab : LabClientBase
{
	private readonly LabHost host;

	public Lab(LabOptions options)
		: this(LabHost.Start(options))
	{
	}

	private Lab(LabHost host)
		: base(host.CreateLocalSession(out _))
	{
		this.host = host;
	}

	public string InstanceId => host.InstanceId;

	public int BoundPort => host.BoundPort;

	protected override void Dispose(bool disposing)
	{
		base.Dispose(disposing);

		if (disposing)
			host.Dispose();
	}
}
