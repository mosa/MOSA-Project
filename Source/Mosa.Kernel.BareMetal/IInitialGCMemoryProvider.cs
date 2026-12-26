// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Runtime;

namespace Mosa.Kernel.BareMetal;

/// <summary>
/// Optional early-boot allocation provider for platforms whose managed and DMA
/// allocations share one owned physical arena.
/// </summary>
public interface IInitialGCMemoryProvider
{
	Pointer AllocateManaged(uint size);
}
