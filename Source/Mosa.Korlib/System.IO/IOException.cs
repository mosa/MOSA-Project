// Copyright (c) MOSA Project. Licensed under the New BSD License.

namespace System.IO;

/// <summary>
/// Represents an error while performing an input or output operation.
/// </summary>
public class IOException : Exception
{
	public IOException()
		: base("An input or output error occurred.")
	{
	}

	public IOException(string message)
		: base(message)
	{
	}
}
