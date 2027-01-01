// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Text;
using Mosa.Utility.Composer.Compiler;
using Mosa.Utility.Composer.Image;
using Mosa.Utility.Composer.System;

namespace Mosa.Utility.Composer;

/// <summary>Inputs and optional outputs for a Composer run. Caller-owned streams are left open.</summary>
public sealed class ComposerRunOptions
{
	public string Kernel { get; set; }
	public string Platform { get; set; }
	public string Image { get; set; }
	public string Specification { get; set; }
	public string Output { get; set; }
	public IList<string> Components { get; } = new List<string>();
	/// <summary>Applied after image specification preparation and before layout resolution and image creation.</summary>
	public ContainerHandler ImageInjection { get; set; }
	/// <summary>Optional image destination; Image remains the image name and selects the image stage.</summary>
	public Stream ImageOutput { get; set; }
	/// <summary>Optional package destination instead of Output. Streams are written at their current position.</summary>
	public Stream PackageOutput { get; set; }
}

/// <summary>The diagnostics from a run, including any failure to write its error package.</summary>
public sealed class ComposerRunResult
{
	internal ComposerRunResult(List<string> warnings, Exception error, Exception packageError)
	{
		Warnings = warnings.AsReadOnly();
		Error = error;
		PackageError = packageError;
	}

	public IReadOnlyList<string> Warnings { get; }
	public Exception Error { get; }
	public Exception PackageError { get; }
	public bool Success => Error == null;
}

/// <summary>Runs the Composer stages over one container.</summary>
public sealed class ComposerRunner
{
	public ComposerRunResult Run(ComposerRunOptions options)
	{
		ArgumentNullException.ThrowIfNull(options);

		var warnings = new List<string>();
		var packages = new List<VirtualPackage>();
		var container = new VirtualContainer();
		Exception error = null;
		Exception packageError = null;
		var packageWriteStarted = false;
		long packageStart = 0;

		try
		{
			if (options.PackageOutput != null && options.PackageOutput.CanSeek)
				packageStart = options.PackageOutput.Position;

			if (options.Output != null && options.PackageOutput != null)
				throw new ArgumentException("Specify either an output path or a package output stream, not both.");

			var runsSystemStage = true;
			var kernel = options.Kernel;

			if (kernel != null && (IsZip(kernel) || IsSpecification(kernel)))
			{
				VirtualPackage package = IsZip(kernel) ? new ZipVirtualPackage(kernel) : new SpecificationVirtualPackage(kernel);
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

				var importedPlatform = container.GetValue("platform");

				if (options.Platform != null && !string.IsNullOrWhiteSpace(importedPlatform)
					&& !options.Platform.Equals(importedPlatform, StringComparison.OrdinalIgnoreCase))
					warnings.Add($"The supplied platform '{options.Platform}' does not match the input package platform '{importedPlatform}'; using '{importedPlatform}'.");
			}
			else if (kernel != null)
			{
				var handler = new KernelFileHandler(kernel, options.Platform);
				handler.Apply(container);
				warnings.AddRange(handler.Warnings);
			}

			if (runsSystemStage)
			{
				var components = new List<VirtualPackage>();

				foreach (var componentFile in options.Components)
				{
					VirtualPackage component = IsZip(componentFile)
						? new ZipVirtualPackage(componentFile)
						: new SpecificationVirtualPackage(componentFile);
					packages.Add(component);
					components.Add(component);
				}

				new SystemBuilder().Build(container, components);

				if (options.Image != null)
					container.CreateManifest("system-manifest.txt");
			}

			var hasPackageOutput = options.Output != null || options.PackageOutput != null;

			if (options.Image == null)
			{
				if (hasPackageOutput)
				{
					if (container.GetFile("system-manifest.txt") == null)
						container.CreateManifest("system-manifest.txt");

					packageWriteStarted = true;
					WritePackage(options, container);
				}
			}
			else
			{
				VirtualPackage specification = null;

				if (options.Specification != null)
				{
					specification = new SpecificationVirtualPackage(options.Specification);
					packages.Add(specification);
				}

				var builder = new ImageBuilder();

				if (!hasPackageOutput)
				{
					if (options.ImageOutput != null)
						builder.Build(container, specification, options.ImageOutput, options.ImageInjection);
					else
					{
						using var stream = File.Create(options.Image);
						builder.Build(container, specification, stream, options.ImageInjection);
					}
				}
				else
				{
					using var memory = new MemoryStream();
					builder.Build(container, specification, memory, options.ImageInjection);

					if (options.ImageOutput != null)
					{
						memory.Position = 0;
						memory.CopyTo(options.ImageOutput);
					}

					PlacePairFirst(container, "image", options.Image);
					container.CreateManifest("image-manifest.txt");

					var imagePackage = new VirtualContainer();
					imagePackage.Add(VirtualFile.FromBytes(options.Image, memory.ToArray()));

					foreach (var file in container.Files.Where(file => file.IsMetadata))
					{
						if (imagePackage.GetFile(file.Name) != null)
							throw new InvalidOperationException($"The metadata file '{file.Name}' conflicts with another image package file.");

						imagePackage.Add(file);
					}

					packageWriteStarted = true;
					WritePackage(options, imagePackage);
				}
			}
		}
		catch (Exception ex)
		{
			error = ex;

			if (options.Output != null || options.PackageOutput != null)
			{
				try
				{
					container.RemoveFile("error.txt");
					container.Add(VirtualFile.FromBytes("error.txt", Encoding.UTF8.GetBytes(ex.Message)).AsMetadata());

					if (options.PackageOutput != null && packageWriteStarted)
					{
						if (!options.PackageOutput.CanSeek)
							throw new InvalidOperationException("Cannot replace a partially written package on a non-seekable stream.");

						options.PackageOutput.Position = packageStart;
						options.PackageOutput.SetLength(packageStart);
					}

					WritePackage(options, container);
				}
				catch (Exception writeError)
				{
					packageError = writeError;
				}
			}
		}
		finally
		{
			foreach (var package in packages)
				(package as IDisposable)?.Dispose();
		}

		return new ComposerRunResult(warnings, error, packageError);
	}

	private static void WritePackage(ComposerRunOptions options, VirtualContainer container)
	{
		if (options.PackageOutput != null)
			ZipPackageWriter.Write(container, options.PackageOutput);
		else
		{
			using var stream = File.Create(options.Output);
			ZipPackageWriter.Write(container, stream);
		}
	}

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
	private static bool IsSpecification(string path) => path.EndsWith(".txt", StringComparison.OrdinalIgnoreCase);
}
