// Copyright (c) MOSA Project. Licensed under the New BSD License.

namespace Mosa.Utility.Composer.Image;

/// <summary>
/// One directory entry's planned on-disk name: the 11-character
/// space-padded short name the entry is created with, and whether
/// the real name also needs VFAT long-file-name entries in front of
/// the short entry.
/// </summary>
internal sealed record PlannedEntry(string Name, string ShortName, bool NeedsLongName);

/// <summary>
/// The name plan for one directory of the image. Every entry's short
/// name is decided before anything is written, so short names cannot
/// collide within the directory: a clean 8.3 name keeps the short
/// name it has always had; a name that needs long-file-name entries
/// keeps the short name the filesystem's conversion produces, unless
/// that name is already taken in the directory — then a
/// Windows-style alias (stem + ~n) is allocated instead.
/// </summary>
internal sealed class DirectoryNamePlan
{
	private readonly Dictionary<string, PlannedEntry> entries = new(StringComparer.OrdinalIgnoreCase);
	private readonly HashSet<string> usedShortNames = new(StringComparer.Ordinal);
	private int nextPlaceholder;

	private DirectoryNamePlan()
	{
	}

	public static DirectoryNamePlan Create(IReadOnlyList<string> names)
	{
		var plan = new DirectoryNamePlan();

		// Clean names first: their short names are reserved, so a
		// converted name or an alias allocated later yields to them.
		foreach (var name in names)
		{
			if (LongFileNames.NeedsLongName(name))
				continue;

			var shortName = LongFileNames.ToShortName(name);
			plan.usedShortNames.Add(shortName);
			plan.entries[name] = new PlannedEntry(name, shortName, false);
		}

		foreach (var name in names)
		{
			if (!LongFileNames.NeedsLongName(name))
				continue;

			var shortName = LongFileNames.ToShortName(name);

			if (!plan.usedShortNames.Add(shortName))
				shortName = LongFileNames.AllocateAlias(name, plan.usedShortNames);

			plan.entries[name] = new PlannedEntry(name, shortName, true);
		}

		return plan;
	}

	public PlannedEntry GetEntry(string name)
		=> entries.TryGetValue(name, out var entry)
			? entry
			: throw new InvalidOperationException($"The name '{name}' is not in the directory's name plan.");

	/// <summary>
	/// A throwaway short name for a placeholder directory entry that
	/// reserves a slot for a long-file-name entry; the placeholder is
	/// overwritten with the long-name bytes before generation moves on.
	/// </summary>
	public string AllocatePlaceholder()
	{
		while (nextPlaceholder < 10000000)
		{
			var candidate = $"~{nextPlaceholder++:D7}LNG";

			if (usedShortNames.Add(candidate))
				return candidate;
		}

		throw new IOException("No placeholder names remain for long file name entries.");
	}
}

/// <summary>
/// VFAT long file name support for the image generator: which names
/// need long-name entries, the short names entries are created with,
/// and the aliases allocated when a converted short name collides.
/// </summary>
internal static class LongFileNames
{
	/// <summary>
	/// The short name the filesystem's conversion produces for a
	/// name: uppercase, split at the last dot, spaces and invalid
	/// characters replaced, base truncated to 8 and extension to 3,
	/// space-padded to 11 characters. This mirrors
	/// FatFileSystem's own conversion exactly, so a name that was
	/// findable by its short name stays findable.
	/// </summary>
	public static string ToShortName(string name)
	{
		var trimmed = name.Trim().ToUpperInvariant();
		var dot = trimmed.LastIndexOf('.');
		var baseName = dot >= 0 ? trimmed[..dot] : trimmed;
		var extension = dot >= 0 ? trimmed[(dot + 1)..] : string.Empty;

		baseName = baseName.TrimEnd();
		if (baseName.Length == 0)
			baseName = "FILE";

		baseName = baseName.Replace(' ', '_');
		extension = extension.Replace(' ', '_');
		baseName = baseName.Length > 8 ? baseName[..8] : baseName.PadRight(8);
		extension = extension.Length > 3 ? extension[..3] : extension.PadRight(3);

		var characters = (baseName + extension).ToCharArray();
		for (var index = 0; index < characters.Length; index++)
		{
			if (!IsValidFatCharacter(characters[index]))
				characters[index] = '_';
		}

		return new string(characters);
	}

	/// <summary>
	/// True when a name is not a clean 8.3 name: the short-name
	/// conversion would lose information (a truncation, a replaced
	/// character, a dropped trailing dot), so the exact name can
	/// only survive on disk as long-file-name entries.
	/// </summary>
	public static bool NeedsLongName(string name)
	{
		var shortName = ToShortName(name);
		var baseName = shortName[..8].TrimEnd();
		var extension = shortName[8..].TrimEnd();
		var reconstructed = extension.Length == 0 ? baseName : baseName + "." + extension;

		return !string.Equals(reconstructed, name.ToUpperInvariant(), StringComparison.Ordinal);
	}

	/// <summary>
	/// A Windows-style alias for a name whose converted short name is
	/// taken: the name's stem, shortened so stem + ~n fits 8
	/// characters, with the first free number. The alias is added to
	/// <paramref name="usedShortNames"/>.
	/// </summary>
	public static string AllocateAlias(string name, HashSet<string> usedShortNames)
	{
		var upper = name.ToUpperInvariant();
		var dot = upper.LastIndexOf('.');
		var baseName = dot >= 0 ? upper[..dot] : upper;
		var extension = dot >= 0 ? upper[(dot + 1)..] : string.Empty;

		var stem = AliasCharacters(baseName);

		if (stem.Length == 0)
			stem = "FILE";

		var aliasExtension = AliasCharacters(extension);

		if (aliasExtension.Length > 3)
			aliasExtension = aliasExtension[..3];

		for (var number = 1; ; number++)
		{
			var suffix = $"~{number}";
			var head = stem.Length > 8 - suffix.Length ? stem[..(8 - suffix.Length)] : stem;
			var candidate = (head + suffix).PadRight(8) + aliasExtension.PadRight(3);

			if (usedShortNames.Add(candidate))
				return candidate;
		}
	}

	// The character set FatFileSystem accepts in a short name
	// (FatFileSystem.IsValidFatCharacter), on the uppercased name.
	private static bool IsValidFatCharacter(char character)
	{
		if (character is >= 'A' and <= 'Z' or >= '0' and <= '9')
			return true;

		const string valid = " !#$%&'()-@^_`{}~";
		foreach (var candidate in valid)
		{
			if (candidate == character)
				return true;
		}

		return false;
	}

	// The characters an alias may use: the set the long-name encoder
	// accepts in a short name.
	private static string AliasCharacters(string value)
	{
		var characters = new List<char>(value.Length);

		foreach (var character in value)
		{
			if (character is >= 'A' and <= 'Z' or >= '0' and <= '9' or '_' or '-' or '$' or '~')
				characters.Add(character);
		}

		return new string(characters.ToArray());
	}
}
