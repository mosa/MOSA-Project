// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Text;
using Mosa.Utility.Pipeline;
using Mosa.Utility.Pipeline.Compiler;
using Mosa.Utility.Pipeline.System;

namespace Mosa.Tool.SystemBuilder;

/// <summary>
/// Stage 2, the System Builder (pipeline specification §7.2): takes the
/// kernel (a kernel package, or the loose kernel binary) and any
/// component packages as arguments, and writes the system package.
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
			Console.Error.WriteLine($"SystemBuilder: {ex.Message}");
			return 1;
		}
	}

	private static int Run(string[] args)
	{
		var options = new SystemBuilderOptions();
		var inputs = new List<string>();

		for (var index = 0; index < args.Length; index++)
		{
			switch (args[index])
			{
				case "-platform":
					options.Platform = Value(args, ref index);
					break;

				case "-o":
				case "-output":
					options.OutputFile = Value(args, ref index);
					break;

				default:
					if (args[index].StartsWith('-'))
						throw new ArgumentException($"Unknown option '{args[index]}'.");
					inputs.Add(args[index]);
					break;
			}
		}

		if (inputs.Count == 0)
			throw new ArgumentException("The kernel is required: a kernel package, or the loose kernel binary.");
		if (options.OutputFile == null)
			throw new ArgumentException("The output file is required: -o {filename}.");

		var packages = new List<VirtualPackage>();
		try
		{
			VirtualContainer input;

			if (IsZip(inputs[0]))
			{
				var kernelPackage = new ZipVirtualPackage(inputs[0]);

				packages.Add(kernelPackage);

				if (!string.Equals(kernelPackage.SpecificationName, "kernel-manifest.txt", StringComparison.OrdinalIgnoreCase))
					throw new InvalidOperationException("The kernel package must contain kernel-manifest.txt at its package root.");

				input = kernelPackage.ReadContainer();
			}
			else
			{
				input = new VirtualContainer();
				new KernelFileHandler(inputs[0], options.Platform).Apply(input);
			}

			var components = new List<VirtualPackage>();

			for (var index = 1; index < inputs.Count; index++)
			{
				VirtualPackage component = IsZip(inputs[index])
					? new ZipVirtualPackage(inputs[index])
					: new SpecificationVirtualPackage(inputs[index]);
				packages.Add(component);
				components.Add(component);
			}

			var system = new Mosa.Utility.Pipeline.System.SystemBuilder().Build(input, components, options);

			// The system package carries the stage's manifest, and every
			// earlier manifest that exists, unchanged (§5.1).
			system.Add(VirtualFile.FromBytes("system-manifest.txt", Encoding.UTF8.GetBytes(system.ToManifestText())));

			using (var stream = File.Create(options.OutputFile))
				ZipPackageWriter.Write(system, stream);

			return 0;
		}
		finally
		{
			foreach (var package in packages)
				(package as IDisposable)?.Dispose();
		}
	}

	private static bool IsZip(string path) => path.EndsWith(".zip", StringComparison.OrdinalIgnoreCase);

	private static string Value(string[] args, ref int index)
	{
		if (index + 1 >= args.Length)
			throw new ArgumentException($"The option '{args[index]}' requires a value.");
		return args[++index];
	}
}
