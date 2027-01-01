// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Globalization;

namespace Mosa.Utility.FuzzyGenerator;

public static class Program
{
	public static int Main(string[] args)
	{
		try
		{
			var generation = 1;
			var seed = 1;
			var count = 10000;
			var perFile = 100;
			string output = null;

			for (var i = 0; i < args.Length; i++)
			{
				var option = args[i];
				if (option == "--help")
				{
					Console.WriteLine("Usage: Mosa.Utility.FuzzyGenerator [--generation 1|2] [--seed INT] [--count INT] [--per-file INT] [--output DIRECTORY]");
					return 0;
				}

				if (++i >= args.Length)
					throw new ArgumentException($"Missing value for {option}.");

				switch (option)
				{
					case "--generation": generation = ParseInt(option, args[i]); break;
					case "--seed": seed = ParseInt(option, args[i]); break;
					case "--count": count = ParseInt(option, args[i]); break;
					case "--per-file": perFile = ParseInt(option, args[i]); break;
					case "--output": output = args[i]; break;
					default: throw new ArgumentException($"Unknown option: {option}.");
				}
			}

			if (generation is not (1 or 2))
				throw new ArgumentException("Generation must be 1 or 2.");
			if (count <= 0 || perFile <= 0)
				throw new ArgumentException("Count and per-file must be positive.");
			if (output != null && string.IsNullOrWhiteSpace(output))
				throw new ArgumentException("Output directory must not be empty.");

			output ??= Path.Combine("Source", "Mosa.UnitTests.Fuzzy", $"Gen{generation}");
			var generator = new FuzzyGenerator(generation, seed, count, perFile);
			generator.WriteTo(output);
			Console.WriteLine($"Generated {count} Gen{generation} tests with seed {seed} in {Path.GetFullPath(output)}.");
			return 0;
		}
		catch (Exception ex) when (ex is ArgumentException or IOException or UnauthorizedAccessException or NotSupportedException)
		{
			Console.Error.WriteLine(ex.Message);
			return 1;
		}
	}

	private static int ParseInt(string option, string value)
	{
		if (!int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var result))
			throw new ArgumentException($"Invalid integer for {option}: {value}.");
		return result;
	}
}
