// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Xunit;

namespace Mosa.DeviceDriver.xUnit;

[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class HalTestCollection
{
	public const string Name = "Static HAL tests";
}
