// Copyright (c) MOSA Project. Licensed under the New BSD License.

namespace Mosa.Utility.Pipeline.System;

/// <summary>
/// The System Builder's parameters; the fields mirror the stage's
/// command line options (pipeline specification §7.2).
/// </summary>
public sealed class SystemBuilderOptions
{
	/// <summary>
	/// -platform — only meaningful with a loose kernel file; recorded in
	/// the system manifest when given, ignored when a kernel package
	/// already carries the platform.
	/// </summary>
	public string Platform { get; set; }

	/// <summary>
	/// -o / -output — the output file (the tool's concern).
	/// </summary>
	public string OutputFile { get; set; }
}
