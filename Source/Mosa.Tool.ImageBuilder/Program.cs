// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Text;
using Mosa.Utility.Pipeline;
using Mosa.Utility.Pipeline.Image;

namespace Mosa.Tool.ImageBuilder;

/// <summary>
/// Stage 3, the Image Builder (pipeline specification §8.7): takes a
/// system package (or the kernel file) as its argument and writes the
/// image — a .zip output name produces the image package, any other
/// name the loose final image (§4.4).
/// </summary>
public static class Program
{
	public static int Main(string[] args)
	{
		try
		{
			return Run(args);
		}
		catch (Exception ex)
		{
			Console.Error.WriteLine($"ImageBuilder: {ex.Message}");
			return 1;
		}
	}

	private static int Run(string[] args)
	{
		var options = new ImageBuilderOptions();
		string input = null;

		for (var index = 0; index < args.Length; index++)
		{
			switch (args[index])
			{
				case "-platform":
					options.Platform = Value(args, ref index);
					break;

				case "-specification":
					options.SpecificationFile = Value(args, ref index);
					break;

				case "-o":
				case "-output":
					options.OutputFile = Value(args, ref index);
					break;

				default:
					if (args[index].StartsWith('-'))
						throw new ArgumentException($"Unknown option '{args[index]}'.");
					if (input != null)
						throw new ArgumentException("Only one input is taken: a system package, or the kernel file.");
					input = args[index];
					break;
			}
		}

		if (input == null)
			throw new ArgumentException("The input is required: a system package, or the kernel file.");
		if (options.OutputFile == null)
			throw new ArgumentException("The output file is required: -o {filename}.");

		var builder = new Mosa.Utility.Pipeline.Image.ImageBuilder();
		var isPackage = options.OutputFile.EndsWith(".zip", StringComparison.OrdinalIgnoreCase);

		// The input package stays open until the output is written: the
		// container's files are references into it.
		ZipVirtualPackage package = null;

		try
		{
			VirtualContainer inputContainer = null;

			if (input.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
			{
				package = new ZipVirtualPackage(input);
				inputContainer = package.ReadContainer();
			}

			VirtualContainer Build(Stream output)
				=> inputContainer != null
					? builder.Build(inputContainer, options, output)
					: builder.Build(input, options, output);

			if (!isPackage)
			{
				using var stream = File.Create(options.OutputFile);
				Build(stream);
				return 0;
			}

			using var memory = new MemoryStream();
			var result = Build(memory);

			// The image package: the image, the image-manifest, and every
			// earlier manifest that exists, unchanged (§5.1).
			var imagePackage = new VirtualContainer();
			var imageName = Path.GetFileNameWithoutExtension(options.OutputFile) + ".img";
			var imageManifest = new VirtualContainer();

			// Keep image= before partition settings, overriding any input value.
			imageManifest.Add("image", imageName);
			imageManifest.CopyFrom(result);
			imageManifest.Add("image", imageName);

			imagePackage.Add(VirtualFile.FromBytes(imageName, memory.ToArray()));
			imagePackage.Add(VirtualFile.FromBytes("image-manifest.txt", Encoding.UTF8.GetBytes(imageManifest.ToManifestText())).AsMetadata());

			foreach (var file in result.Files.Where(file => file.IsMetadata))
			{
				if (string.Equals(file.Name, "image-manifest.txt", StringComparison.OrdinalIgnoreCase))
					continue;

				if (imagePackage.GetFile(file.Name) != null)
					throw new InvalidOperationException($"The metadata file '{file.Name}' conflicts with another image package file.");

				imagePackage.Add(file);
			}

			using (var stream = File.Create(options.OutputFile))
				ZipPackageWriter.Write(imagePackage, stream);

			return 0;
		}
		finally
		{
			package?.Dispose();
		}
	}

	private static string Value(string[] args, ref int index)
	{
		if (index + 1 >= args.Length)
			throw new ArgumentException($"The option '{args[index]}' requires a value.");
		return args[++index];
	}
}
