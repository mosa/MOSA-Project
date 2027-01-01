// Copyright (c) MOSA Project. Licensed under the New BSD License.

namespace Mosa.Utility.Composer;

/// <summary>
/// One step of a stage's handler chain. A handler performs its actions
/// on the caller's one container, in place: handlers are passes over
/// the container, and a stage is a fixed chain of them. Importing an
/// input package into the container is the caller's work, done before
/// the chain runs — it is not a handler.
/// </summary>
public abstract class ContainerHandler
{
	public abstract void Apply(VirtualContainer container);
}

/// <summary>
/// Runs a stage's fixed handler chain, in order, over the container.
/// </summary>
public static class HandlerChain
{
	public static void RunChain(VirtualContainer container, params ContainerHandler[] chain)
	{
		ArgumentNullException.ThrowIfNull(container);
		ArgumentNullException.ThrowIfNull(chain);

		foreach (var handler in chain)
			handler?.Apply(container);
	}
}
