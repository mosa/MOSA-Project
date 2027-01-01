// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Globalization;

namespace Mosa.Utility.Composer.Image;

internal enum SizeKind
{
	Fixed,
	Plus,
	Auto,
	Rest
}

/// <summary>
/// A size as written in a specification (Composer specification §8.2):
/// a fixed amount, +amount (content plus headroom), auto (fits the
/// content), or rest (all remaining space). Amounts are a number with
/// an optional suffix — B, K, M, G (KB, MB, GB mean the same) — and
/// all units are binary: 1K is 1024 bytes, 1M is 1024K.
/// </summary>
internal readonly struct SizeValue
{
	public SizeKind Kind { get; }

	public long Amount { get; }

	private SizeValue(SizeKind kind, long amount)
	{
		Kind = kind;
		Amount = amount;
	}

	public static SizeValue Parse(string text, string key)
	{
		ArgumentException.ThrowIfNullOrEmpty(text);

		var value = text.Trim();

		if (value.Equals("auto", StringComparison.OrdinalIgnoreCase))
			return new SizeValue(SizeKind.Auto, 0);

		if (value.Equals("rest", StringComparison.OrdinalIgnoreCase))
			return new SizeValue(SizeKind.Rest, 0);

		if (value.StartsWith('+'))
			return new SizeValue(SizeKind.Plus, ParseAmount(value[1..], key));

		return new SizeValue(SizeKind.Fixed, ParseAmount(value, key));
	}

	public static long ParseAmount(string text, string key)
	{
		var value = (text ?? string.Empty).Trim();
		var multiplier = 1L;
		var number = value;

		foreach (var (suffix, factor) in new[] { ("GB", 1L << 30), ("MB", 1L << 20), ("KB", 1L << 10), ("G", 1L << 30), ("M", 1L << 20), ("K", 1L << 10), ("B", 1L) })
		{
			if (value.EndsWith(suffix, StringComparison.OrdinalIgnoreCase))
			{
				multiplier = factor;
				number = value[..^suffix.Length];
				break;
			}
		}

		if (!decimal.TryParse(number, NumberStyles.Number, CultureInfo.InvariantCulture, out var amount) || amount < 0)
			throw new FormatException($"The {key} size '{text}' is not a valid size: a number with an optional B, K, M, or G suffix is expected.");

		return (long)(amount * multiplier);
	}

	/// <summary>
	/// Formats a byte count the way the specifications write sizes:
	/// an exact G, M, or K amount when the count divides evenly.
	/// </summary>
	public static string Format(long bytes)
	{
		if (bytes % (1L << 30) == 0)
			return $"{bytes / (1L << 30)}G";
		if (bytes % (1L << 20) == 0)
			return $"{bytes / (1L << 20)}M";
		if (bytes % (1L << 10) == 0)
			return $"{bytes / (1L << 10)}K";
		return bytes.ToString(CultureInfo.InvariantCulture);
	}
}
