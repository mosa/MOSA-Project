// Copyright (c) MOSA Project. Licensed under the New BSD License.

namespace Mosa.Utility.Pipeline;

/// <summary>
/// One step of a stage's handler chain. A handler performs its actions on
/// the stage's working container — a fresh container the stage creates
/// for the run. An input container is never mutated: the chain's first
/// handler copies it in.
/// </summary>
public abstract class ContainerHandler
{
	public abstract void Apply(VirtualContainer container);
}

/// <summary>
/// The first handler of a stage's chain: copies the previous stage's
/// container into the working container.
/// </summary>
public sealed class InputHandler : ContainerHandler
{
	private readonly VirtualContainer source;

	public InputHandler(VirtualContainer source)
	{
		ArgumentNullException.ThrowIfNull(source);

		this.source = source;
	}

	public override void Apply(VirtualContainer container) => container.CopyFrom(source);
}

/// <summary>
/// Runs a stage's fixed handler chain, in order, over its working container.
/// </summary>
public static class HandlerChain
{
	public static VirtualContainer RunChain(VirtualContainer working, params ContainerHandler[] chain)
	{
		ArgumentNullException.ThrowIfNull(working);
		ArgumentNullException.ThrowIfNull(chain);

		foreach (var handler in chain)
			handler?.Apply(working);

		return working;
	}
}
