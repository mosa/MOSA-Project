// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Diagnostics;
using Mosa.Compiler.Framework;
using Mosa.Compiler.MosaTypeSystem.CLR;
using Mosa.Compiler.Platforms;
using Mosa.Utility.Configuration;

namespace Mosa.Tool.Compiler;

/// <summary>
/// Compiler
/// </summary>
public class Compiler
{
	#region Data

	private readonly Stopwatch Stopwatch = new();
	private readonly MosaSettings MosaSettings = new();

	#endregion Data

	#region Public Methods

	/// <summary>
	/// Runs the command line parser and the compilation process.
	/// </summary>
	/// <param name="args">The command line arguments.</param>
	public int Run(string[] args)
	{
		RegisterPlatforms();

		// always print header with version information
		Console.WriteLine("MOSA Compiler, Version {0}.", CompilerVersion.VersionString);
		Console.WriteLine("Copyright 2026 by the MOSA Project. Licensed under the New BSD License.");

		//OutputStatus($"Current Directory: {Environment.CurrentDirectory}");

		Stopwatch.Start();

		try
		{
			var arguments = args.ToList();
			string compileFilter = null;
			var filterIndex = arguments.IndexOf("-compile-filter");
			if (filterIndex >= 0)
			{
				if (filterIndex + 1 >= arguments.Count || string.IsNullOrWhiteSpace(arguments[filterIndex + 1]) || arguments[filterIndex + 1].StartsWith('-') || arguments.LastIndexOf("-compile-filter") != filterIndex)
				{
					OutputStatus("ERROR: -compile-filter requires one non-empty method or type name substring.");
					return 1;
				}

				compileFilter = arguments[filterIndex + 1];
				arguments.RemoveRange(filterIndex, 2);
			}

			MosaSettings.LoadAppLocations();
			MosaSettings.SetDefaultSettings();
			MosaSettings.LoadArguments(arguments.ToArray());
			MosaSettings.NormalizeSettings();
			MosaSettings.ResolveDefaults();
			SetRequiredSettings(MosaSettings);
			MosaSettings.ResolveFileAndPathSettings();
			MosaSettings.AddStandardPlugs();
			MosaSettings.ExpandSearchPaths();

			if (MosaSettings.SourceFiles == null || MosaSettings.SourceFiles.Count == 0)
			{
				OutputStatus("ERROR: No input file(s) specified.");
				return 1;
			}

			OutputStatus($"Compiling: {MosaSettings.SourceFiles[0]}");

			var compiler = new MosaCompiler(MosaSettings, CreateCompilerHooks(), new ClrModuleLoader(), new ClrTypeResolver());

			if (compileFilter == null && string.IsNullOrEmpty(compiler.MosaSettings.OutputFile))
			{
				OutputStatus("ERROR: No output file specified.");
				return 1;
			}

			if (compiler.MosaSettings.Platform == null)
			{
				OutputStatus("ERROR: No Architecture specified.");
				return 1;
			}

			Trace.Listeners.Add(new TextWriterTraceListener(Console.Out));
			Debug.AutoFlush = true;

			OutputStatus($"Input file(s): {string.Join(", ", new List<string>(compiler.MosaSettings.SourceFiles.ToArray()))}");
			//OutputStatus($"Search Folder(s): {string.Join(", ", new List<string>(compiler.MosaSettings.SearchPaths.ToArray()))}");
			OutputStatus($"Output file: {compiler.MosaSettings.OutputFile}");
			OutputStatus($"Available Cores: {Environment.ProcessorCount} | Max Threads: {compiler.MosaSettings.MaxThreads}");
			ReportProcessAffinity();
			OutputStatus($"Platform: {compiler.MosaSettings.Platform} | Optimization Level: {OptimizationLevel.GetDescription(compiler.MosaSettings)}");

			try
			{
				compiler.Load();

				if (compileFilter == null)
				{
					compiler.Compile();
				}
				else
				{
					var methods = compiler.TypeSystem.AllTypes
						.Where(type => !type.IsModule && !type.IsInterface && !type.HasOpenGenericParams && !type.IsPointer)
						.SelectMany(type => type.Methods)
						.Where(method => method.FullName.Contains(compileFilter, StringComparison.Ordinal)
							&& (!method.IsAbstract || method.HasImplementation)
							&& !method.HasOpenGenericParams && !method.IsCompilerGenerated)
						.ToList();

					if (methods.Count == 0)
					{
						OutputStatus($"ERROR: No compilable methods match '{compileFilter}'.");
						return 1;
					}

					OutputStatus($"Compile-only mode: {methods.Count} method(s); no image is linked or executed.");
					foreach (var method in methods)
					{
						OutputStatus($"Checking: {method.FullName}");
						compiler.CompileSingleMethod(method);
						if (!compiler.IsSuccess)
							return 1;
					}
				}

				if (!compiler.IsSuccess)
					return 1;
			}
			finally
			{
				compiler.Dispose();
			}
		}
		catch (Exception ex)
		{
			OutputStatus($"Exception: {ex.Message}");
			OutputStatus($"Exception: {ex.StackTrace}");
			return 1;
		}

		return 0;
	}

	private static void RegisterPlatforms()
	{
		PlatformRegistrations.Register();
	}

	#endregion Public Methods

	#region Private Methods

	private static void SetRequiredSettings(MosaSettings mosaSettings)
	{
		mosaSettings.LauncherExit = false;
	}

	private CompilerHooks CreateCompilerHooks()
	{
		var compilerHooks = new CompilerHooks
		{
			NotifyEvent = NotifyEvent,
		};

		return compilerHooks;
	}

	private void NotifyEvent(CompilerEvent compilerEvent, string message, int threadID)
	{
		if (!CompilerHooks.IsStandardNotifyEvent(compilerEvent))
			return;

		if (compilerEvent == CompilerEvent.Diagnostic && !MosaSettings.Diagnostic)
			return;

		OutputStatus(CompilerHooks.GetStandardNotifyEventStatus(compilerEvent, message));
	}

	private void OutputStatus(string status)
	{
		Console.WriteLine($"{Stopwatch.Elapsed.TotalSeconds:00.00} | {status}");
	}

	private void ReportProcessAffinity()
	{
		OutputStatus($"Process ID: {Environment.ProcessId}");

		if (!OperatingSystem.IsWindows())
		{
			OutputStatus("Process affinity check is currently only reported on Windows.");
			return;
		}

		try
		{
			using var process = Process.GetCurrentProcess();

			var affinity = (ulong)process.ProcessorAffinity.ToInt64();
			var logicalCores = Environment.ProcessorCount;
			OutputStatus($"Process Affinity Mask: 0x{affinity:X}");

			if (logicalCores > 63)
			{
				OutputStatus("Affinity check is limited when more than 63 logical cores are available.");
				return;
			}

			var expectedMask = (1UL << logicalCores) - 1;
			OutputStatus($"Expected Full Mask: 0x{expectedMask:X}");

			if (affinity != expectedMask)
			{
				OutputStatus("WARNING: Process affinity appears restricted.");
			}
			else
			{
				OutputStatus("Process affinity appears unrestricted.");
			}
		}
		catch (Exception ex)
		{
			OutputStatus($"Process affinity check unavailable: {ex.Message}");
		}
	}

	#endregion Private Methods
}
