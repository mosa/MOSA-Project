// Copyright (c) MOSA Project. Licensed under the New BSD License.

namespace Mosa.Utility.Lab;

// What the session holding a device says its work on it is
// (protocol 5.13). Runtime state only: never persisted.
public sealed record DeviceActivity(Session Owner, string Status, string Description, DateTimeOffset Since)
{
	// The description is always quoted on the wire, whatever it contains.
	internal static string QuoteText(string text) => "\"" + text.Replace("\\", "\\\\").Replace("\"", "\\\"") + "\"";

	internal static bool IsStatusWord(string word) => word.Length > 0 && word.All(c => char.IsAsciiLetterOrDigit(c) || c == '-');
}
