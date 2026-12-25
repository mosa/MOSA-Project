// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Xunit;

namespace Mosa.Compiler.Framework.xUnit;

public sealed class CopilotInstructionsTests
{
	[Fact]
	public void RepositoryHasOneCanonicalCopilotInstructionsFile()
	{
		var directory = new DirectoryInfo(AppContext.BaseDirectory);

		while (directory != null && !File.Exists(Path.Combine(directory.FullName, "Source", "Mosa.sln")))
		{
			directory = directory.Parent;
		}

		Assert.True(directory != null, "Could not locate the MOSA repository root.");

		var root = directory.FullName;
		var canonicalPath = Path.Combine(root, ".github", "copilot-instructions.md");
		var nestedPath = Path.Combine(root, "Source", ".github", "copilot-instructions.md");

		Assert.True(File.Exists(canonicalPath), "The repository-wide Copilot instructions are missing.");
		Assert.False(File.Exists(nestedPath), "Remove the divergent Source-level Copilot instructions.");

		var instructions = File.ReadAllText(canonicalPath);

		Assert.Contains("## BitTracker Stage", instructions);
		Assert.Contains("Mosa.UnitTests.Fuzzy", instructions);
		Assert.Contains("**Driver interrupt handlers**", instructions);
		Assert.Contains("Do not allocate managed memory on the device-driver IRQ path", instructions);
		Assert.Contains("**ARM64 status**", instructions);
		Assert.Contains("**Naming**", instructions);
		Assert.Contains("## TinyCoreLib", instructions);
		Assert.DoesNotContain("## Azure Tools Guidelines", instructions);
	}
}
