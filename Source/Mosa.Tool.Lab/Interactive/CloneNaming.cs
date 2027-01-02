// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Utility.Lab;

namespace Mosa.Tool.Lab;

internal static class CloneNaming
{
	// Sends clone commands as <source>-<n>, skipping registered names and
	// moving on when one is taken before the command arrives. Returns the
	// final reply line.
	public static string Clone(string source, IReadOnlySet<string> taken, Func<string, string> send)
	{
		for (var suffix = 1; ; suffix++)
		{
			var name = $"{source}-{suffix}";

			if (taken.Contains(name))
				continue;

			var reply = send($"clone device={Channel.Quote(source)} name={Channel.Quote(name)}");

			// A taken MAC is also already-registered, but no suffix would cure it.
			if (!reply.StartsWith("ERR already-registered Device name ", StringComparison.Ordinal))
				return reply;
		}
	}
}
