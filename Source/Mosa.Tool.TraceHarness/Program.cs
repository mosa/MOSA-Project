// Copyright (c) MOSA Project. Licensed under the New BSD License.

namespace Mosa.Tool.TraceHarness;

/// <summary>
/// Class containing the entry point of the program.
/// </summary>
internal static class Program
{
	/// <summary>
	/// Main entry point for the trace harness.
	/// </summary>
	/// <param name="args">The command line arguments.</param>
	internal static void Main(string[] args)
	{
		var compiler = new TraceCompiler();

		var returnCode = compiler.Run(args);

		Environment.Exit(returnCode);
	}
}
