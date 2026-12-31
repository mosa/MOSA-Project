// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Text;
using Mosa.Utility.Composer;
using Mosa.Utility.Composer.Compiler;
using Mosa.Utility.Composer.Image;
using Mosa.Utility.Composer.System;

namespace Mosa.Tool.Composer;

/// <summary>
/// The Composer tool: the runner as a command line. The
/// parameters are placements into the one container — the kernel=
/// and platform= pairs always at the front, the component packages
/// placed when the System stage runs, the image specification when
/// the Image stage runs:
///
///   Mosa.Tool.Composer -kernel mosa.bin -platform x86
///       -image image-nova-x86.img -o package.zip
///       {component.zip|component.txt} ...
///
/// -kernel takes the input: a loose kernel file, a kernel package,
/// or a system package; the stage the run starts at is discovered
/// from it. -platform is a source only for a loose kernel file; a
/// package's platform is never overridden. Each trailing argument
/// is a component, a package (.zip) or a bare component
/// specification (.txt). The outputs follow the parameters given:
/// no -image, no image file is built (the run stops at the System
/// stage); no -o, no package is written. With both, the package
/// contains the image under its -image name; with -image alone,
/// the loose image is written under that name; with -o alone, the
/// package is the system package. The parameters are optional
/// placements: the tool validates nothing up front. A value a
/// stage needs and cannot resolve — the kernel, the platform —
/// fails that stage, at that time (the Image stage's dependency
/// resolution, §8.1; the Lab likewise).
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
			Console.Error.WriteLine($"Composer: {ex.Message}");
			return 1;
		}
	}

	private static int Run(string[] args)
	{
		string kernel = null;
		string platform = null;
		string imageName = null;
		string specificationFile = null;
		string outputFile = null;
		var componentFiles = new List<string>();

		for (var index = 0; index < args.Length; index++)
		{
			switch (args[index])
			{
				case "-kernel":
					kernel = Value(args, ref index);
					break;

				case "-platform":
					platform = Value(args, ref index);
					break;

				case "-image":
					imageName = Value(args, ref index);
					break;

				case "-specification":
					specificationFile = Value(args, ref index);
					break;

				case "-o":
				case "-output":
					outputFile = Value(args, ref index);
					break;

				default:
					if (args[index].StartsWith('-'))
						throw new ArgumentException($"Unknown option '{args[index]}'.");
					componentFiles.Add(args[index]);
					break;
			}
		}

		var packages = new List<VirtualPackage>();
		VirtualContainer container = null;

		try
		{
			container = new VirtualContainer();
			var runsSystemStage = true;

			if (kernel != null && IsZip(kernel))
			{
				var package = new ZipVirtualPackage(kernel);
				packages.Add(package);

				switch (package.SpecificationName.ToLowerInvariant())
				{
					case "kernel-manifest.txt":
						break;

					case "system-manifest.txt":
						runsSystemStage = false;
						break;

					default:
						throw new InvalidOperationException($"The package '{kernel}' is not a Composer input: it carries '{package.SpecificationName}' at its root. A kernel package (kernel-manifest.txt) or a system package (system-manifest.txt) is expected.");
				}

				container.CopyFrom(package.ReadContainer());
				PlaceKernelAndPlatformFirst(container);
			}
			else if (kernel != null)
			{
				new KernelFileHandler(kernel, platform).Apply(container);
			}

			if (runsSystemStage)
			{
				var components = new List<VirtualPackage>();

				foreach (var componentFile in componentFiles)
				{
					VirtualPackage component = IsZip(componentFile)
						? new ZipVirtualPackage(componentFile)
						: new SpecificationVirtualPackage(componentFile);
					packages.Add(component);
					components.Add(component);
				}

				new SystemBuilder().Build(container, components);

				// The system manifest is created at the stage boundary,
				// from the container as Stage 2 left it, when the run
				// continues to the Image stage — so the image package
				// carries all three manifests (§5.1). Created later, it
				// would describe the wrong container.
				if (imageName != null)
					container.CreateManifest("system-manifest.txt");
			}

			if (imageName == null)
			{
				if (outputFile != null)
				{
					// A manifest the input already carries travels
					// forward unchanged; one is created only when the
					// container does not already hold it (§5.1).
					if (container.GetFile("system-manifest.txt") == null)
						container.CreateManifest("system-manifest.txt");

					using (var stream = File.Create(outputFile))
						ZipPackageWriter.Write(container, stream);
				}

				return 0;
			}

			// The Image stage: the specification is placed now, when its stage runs.
			VirtualPackage specification = null;

			if (specificationFile != null)
			{
				specification = new SpecificationVirtualPackage(specificationFile);
				packages.Add(specification);
			}

			var builder = new ImageBuilder();

			if (outputFile == null)
			{
				using var stream = File.Create(imageName);
				builder.Build(container, specification, stream);
				return 0;
			}

			using var memory = new MemoryStream();
			builder.Build(container, specification, memory);

			// The image package: the image, the image-manifest (leading
			// with the image= pair), and every metadata file the
			// container carries — the manifests and specification files
			// of every stage, as records (§5.1).
			PlacePairFirst(container, "image", imageName);
			container.CreateManifest("image-manifest.txt");

			var imagePackage = new VirtualContainer();
			imagePackage.Add(VirtualFile.FromBytes(imageName, memory.ToArray()));

			foreach (var file in container.Files.Where(file => file.IsMetadata))
			{
				if (imagePackage.GetFile(file.Name) != null)
					throw new InvalidOperationException($"The metadata file '{file.Name}' conflicts with another image package file.");

				imagePackage.Add(file);
			}

			using (var stream = File.Create(outputFile))
				ZipPackageWriter.Write(imagePackage, stream);

			return 0;
		}
		catch (Exception ex)
		{
			// The failure is recorded in the container as metadata, and
			// a package the parameters asked for is still written — the
			// container as it stands, plus error.txt — so the failure
			// travels with the record set (§5.1). The error itself is
			// reported as before.
			if (container != null && outputFile != null)
			{
				try
				{
					container.RemoveFile("error.txt");
					container.Add(VirtualFile.FromBytes("error.txt", Encoding.UTF8.GetBytes(ex.Message)).AsMetadata());

					using var stream = File.Create(outputFile);
					ZipPackageWriter.Write(container, stream);
				}
				catch
				{
					// A failed failure-package must not mask the real error.
				}
			}

			throw;
		}
		finally
		{
			foreach (var package in packages)
				(package as IDisposable)?.Dispose();
		}
	}

	/// <summary>
	/// The kernel= and platform= pairs are always the container's first
	/// pairs, in that order — an import may have placed them anywhere.
	/// </summary>
	private static void PlaceKernelAndPlatformFirst(VirtualContainer container)
	{
		var platform = FindPair(container, "platform");
		var kernel = FindPair(container, "kernel");

		if (platform != null)
			container.AddFirst("platform", platform.Value, platform.Comment);
		if (kernel != null)
			container.AddFirst("kernel", kernel.Value, kernel.Comment);
	}

	private static void PlacePairFirst(VirtualContainer container, string name, string value)
	{
		var existing = FindPair(container, name);
		container.AddFirst(name, value, existing?.Comment);
	}

	private static NameValueItem FindPair(VirtualContainer container, string name)
		=> container.NameValues.FirstOrDefault(pair => string.Equals(pair.Name, name, StringComparison.OrdinalIgnoreCase));

	private static bool IsZip(string path) => path.EndsWith(".zip", StringComparison.OrdinalIgnoreCase);

	private static string Value(string[] args, ref int index)
	{
		if (index + 1 >= args.Length)
			throw new ArgumentException($"The option '{args[index]}' requires a value.");
		return args[++index];
	}
}
