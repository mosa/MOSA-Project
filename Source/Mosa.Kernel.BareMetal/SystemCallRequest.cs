// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Kernel.BareMetal.IPC;

namespace Mosa.Kernel.BareMetal;

/// <summary>
/// Identifies one system-call operation and its eventual response.
/// </summary>
public sealed class SystemCallRequest
{
	internal readonly Thread Owner;
	internal bool Completed = false;
	internal bool Cancelled = false;
	internal object Response = null;
	internal MessageQueue ServiceQueue;

	internal SystemCallRequest(Thread owner)
	{
		Owner = owner;
	}
}
