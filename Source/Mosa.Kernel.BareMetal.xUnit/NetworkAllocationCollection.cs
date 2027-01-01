// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Xunit;

namespace Mosa.Kernel.BareMetal.xUnit;

[CollectionDefinition(Name, DisableParallelization = true)]
public class NetworkAllocationCollection
{
	public const string Name = "Network allocation measurements";
}
