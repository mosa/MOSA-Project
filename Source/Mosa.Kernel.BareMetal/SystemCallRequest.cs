// Copyright (c) MOSA Project. Licensed under the New BSD License.

namespace Mosa.Kernel.BareMetal;

/// <summary>
/// Identifies one system-call operation and its eventual response.
/// </summary>
public sealed class SystemCallRequest
{
	internal readonly Thread Owner;
	internal readonly bool Legacy;
	internal bool Completed = false;
	internal object Response = null;

	internal SystemCallRequest(Thread owner, bool legacy)
	{
		Owner = owner;
		Legacy = legacy;
	}
}
