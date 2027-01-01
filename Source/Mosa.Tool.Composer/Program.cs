// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Utility.Composer;

namespace Mosa.Tool.Composer;

/// <summary>The Composer runner as a command line.</summary>
public static class Program
{
	public static int Main(string[] args)
	{
		try
		{
			var options = new ComposerRunOptions { InputStage = ComposerInputStage.Kernel };

			for (var index = 0; index < args.Length; index++)
			{
				switch (args[index])
				{
					case "-kernel":
						options.Kernel = Value(args, ref index);
						break;
					case "-platform":
						options.Platform = Value(args, ref index);
						break;
					case "-image":
						options.Image = Value(args, ref index);
						break;
					case "-specification":
						options.Specification = Value(args, ref index);
						break;
					case "-o":
					case "-output":
						options.Output = Value(args, ref index);
						break;
					default:
						if (args[index].StartsWith('-'))
							throw new ArgumentException($"Unknown option '{args[index]}'.");
						options.Components.Add(args[index]);
						break;
				}
			}

			var result = new ComposerRunner().Run(options);

			foreach (var warning in result.Warnings)
				Console.Error.WriteLine($"Warning: {warning}");

			if (result.Error != null)
				Console.Error.WriteLine($"Composer: {result.Error.Message}");
			if (result.PackageError != null)
				Console.Error.WriteLine($"Composer: Could not write failure package: {result.PackageError.Message}");

			return result.Success ? 0 : 1;
		}
		catch (Exception ex)
		{
			Console.Error.WriteLine($"Composer: {ex.Message}");
			return 1;
		}
	}

	private static string Value(string[] args, ref int index)
	{
		if (index + 1 >= args.Length)
			throw new ArgumentException($"The option '{args[index]}' requires a value.");
		return args[++index];
	}
}
