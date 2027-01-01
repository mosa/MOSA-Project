// Copyright (c) MOSA Project. Licensed under the New BSD License.

namespace Mosa.BareMetal.Nova.Console;

public interface IApp
{
	string Name { get; }

	string Description { get; }

	void Execute();
}
