// Copyright (c) MOSA Project. Licensed under the New BSD License.

// MOSA Trace Harness (added for headless per-stage method tracing)
//
// A headless companion to Mosa.Tool.Compiler that dumps, for each selected
// method, the method's IR after every method-compiler stage plus the
// per-transform trace - the same data the Explorer GUI shows - into plain
// text files. It uses only the existing CompilerHooks trace delegates
// (NotifyMethodInstructionTrace / NotifyMethodTranformTrace /
// GetMethodTraceLevel), exactly as Mosa.Tool.Explorer wires them; no
// compiler changes are required.
//
// Extra arguments (all other arguments are the standard compiler ones):
//   -trace-method <substring>   method FullName substring to trace (repeatable, required)
//   -trace-dir <path>           output directory for the trace files (required)
//
// Each traced method produces up to three files in the trace directory:
//   <Method>.stages.txt       IR dump after each method-compiler stage
//   <Method>.transforms.txt   IR dump after each individual transform step
//   <Method>.debug.txt        per-method debug/counter trace logs
// plus a manifest.txt describing the run and the stage order per method.

using System.Diagnostics;
using System.Text;
using Mosa.Compiler.Framework;
using Mosa.Compiler.MosaTypeSystem;
using Mosa.Compiler.MosaTypeSystem.CLR;
using Mosa.Compiler.Platforms;
using Mosa.Utility.Configuration;

namespace Mosa.Tool.TraceHarness;

/// <summary>
/// Trace Compiler
/// </summary>
public class TraceCompiler
{
	#region Data

	private readonly Stopwatch Stopwatch = new();
	private readonly MosaSettings MosaSettings = new();

	private readonly List<string> TraceFilters = new();
	private string TraceDirectory;

	private readonly object FileLock = new();
	private readonly Dictionary<MosaMethod, TracedMethodFiles> TracedMethods = new();

	private sealed class TracedMethodFiles
	{
		public string BaseName;
		public readonly List<string> StageNames = new();
	}

	#endregion Data

	#region Public Methods

	/// <summary>
	/// Runs the command line parser and the compilation process.
	/// </summary>
	/// <param name="args">The command line arguments.</param>
	public int Run(string[] args)
	{
		RegisterPlatforms();

		Console.WriteLine("MOSA Trace Harness, Version {0}.", CompilerVersion.VersionString);
		Console.WriteLine("Copyright 2026 by the MOSA Project. Licensed under the New BSD License.");

		Stopwatch.Start();

		try
		{
			var arguments = args.ToList();

			// Extract the harness-specific arguments; everything else is passed to MosaSettings.
			for (var i = 0; i < arguments.Count; i++)
			{
				if (arguments[i] == "-trace-method" || arguments[i] == "-trace-dir")
				{
					if (i + 1 >= arguments.Count || string.IsNullOrWhiteSpace(arguments[i + 1]) || arguments[i + 1].StartsWith('-'))
					{
						OutputStatus($"ERROR: {arguments[i]} requires one non-empty value.");
						return 1;
					}

					if (arguments[i] == "-trace-method")
						TraceFilters.Add(arguments[i + 1]);
					else
						TraceDirectory = arguments[i + 1];

					arguments.RemoveRange(i, 2);
					i--;
				}
			}

			if (TraceFilters.Count == 0)
			{
				OutputStatus("ERROR: At least one -trace-method <method name substring> is required.");
				return 1;
			}

			if (string.IsNullOrWhiteSpace(TraceDirectory))
			{
				OutputStatus("ERROR: -trace-dir <output directory> is required.");
				return 1;
			}

			Directory.CreateDirectory(TraceDirectory);
			if (Directory.EnumerateFileSystemEntries(TraceDirectory).Any())
			{
				OutputStatus("ERROR: The trace directory must be empty to avoid mixing or overwriting runs.");
				return 1;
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

			if (compiler.MosaSettings.Platform == null)
			{
				OutputStatus("ERROR: No Architecture specified.");
				return 1;
			}

			Trace.Listeners.Add(new TextWriterTraceListener(Console.Out));
			Debug.AutoFlush = true;

			OutputStatus($"Input file(s): {string.Join(", ", new List<string>(compiler.MosaSettings.SourceFiles.ToArray()))}");
			OutputStatus($"Platform: {compiler.MosaSettings.Platform} | Optimization Level: {OptimizationLevel.GetDescription(compiler.MosaSettings)}");
			OutputStatus($"Trace filter(s): {string.Join(", ", TraceFilters)}");
			OutputStatus($"Trace directory: {Path.GetFullPath(TraceDirectory)}");

			try
			{
				compiler.Load();

				var methods = compiler.TypeSystem.AllTypes
					.Where(type => !type.IsModule && !type.IsInterface && !type.HasOpenGenericParams && !type.IsPointer)
					.SelectMany(type => type.Methods)
					.Where(method => TraceFilters.Any(filter => method.FullName.Contains(filter, StringComparison.Ordinal))
						&& (!method.IsAbstract || method.HasImplementation)
						&& !method.HasOpenGenericParams && !method.IsCompilerGenerated)
					.ToList();

				foreach (var filter in TraceFilters)
				{
					if (!methods.Any(method => method.FullName.Contains(filter, StringComparison.Ordinal)))
					{
						OutputStatus($"ERROR: No compilable methods match '{filter}'.");
						return 1;
					}
				}

				OutputStatus($"Trace mode: {methods.Count} method(s); no image is linked or executed.");

				foreach (var method in methods)
				{
					OutputStatus($"Tracing: {method.FullName}");
					compiler.CompileSingleMethod(method);

					if (!compiler.IsSuccess)
						return 1;
				}

				WriteManifest(compiler);

				OutputStatus($"Trace files written to: {Path.GetFullPath(TraceDirectory)}");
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
			NotifyTraceLog = NotifyTraceLog,
			NotifyMethodInstructionTrace = NotifyMethodInstructionTrace,
			NotifyMethodTranformTrace = NotifyMethodTranformTrace,
			GetMethodTraceLevel = GetMethodTraceLevel,
		};

		return compilerHooks;
	}

	private bool IsTraced(MosaMethod method)
	{
		return method != null && TraceFilters.Any(filter => method.FullName.Contains(filter, StringComparison.Ordinal));
	}

	private int? GetMethodTraceLevel(MosaMethod method) => IsTraced(method) ? 10 : -1;

	private CompilerHooks.NotifyTraceLogHandler NotifyMethodInstructionTrace(MosaMethod method)
	{
		if (!IsTraced(method))
			return null;

		return traceLog => AppendTrace(method, "stages", $"STAGE: {traceLog.Stage} (version {traceLog.Version})", traceLog);
	}

	private CompilerHooks.NotifyTraceLogHandler NotifyMethodTranformTrace(MosaMethod method)
	{
		if (!IsTraced(method))
			return null;

		return traceLog => AppendTrace(method, "transforms", $"TRANSFORM: {traceLog.Stage} step {traceLog.Step} (version {traceLog.Version})", traceLog);
	}

	private void NotifyTraceLog(TraceLog traceLog)
	{
		if (traceLog.Method == null || !IsTraced(traceLog.Method))
			return;

		if (traceLog.Type is not (TraceType.MethodDebug or TraceType.MethodCounters))
			return;

		if (traceLog.Lines.Count == 0)
			return;

		var section = traceLog.Section != null ? $"{traceLog.Stage}-{traceLog.Section}" : traceLog.Stage;

		AppendTrace(traceLog.Method, "debug", $"{traceLog.Type}: {section} (version {traceLog.Version})", traceLog);
	}

	private void AppendTrace(MosaMethod method, string kind, string header, TraceLog traceLog)
	{
		var files = GetOrCreateFiles(method);

		lock (FileLock)
		{
			using (var writer = new StreamWriter(Path.Combine(TraceDirectory, $"{files.BaseName}.{kind}.txt"), append: true))
			{
				writer.WriteLine($"===== {header} =====");

				foreach (var line in traceLog.Lines)
				{
					writer.WriteLine(line);
				}

				writer.WriteLine();
			}

			if (kind == "stages")
			{
				files.StageNames.Add(traceLog.Stage);
			}
		}
	}

	private TracedMethodFiles GetOrCreateFiles(MosaMethod method)
	{
		lock (FileLock)
		{
			if (!TracedMethods.TryGetValue(method, out var files))
			{
				files = new TracedMethodFiles { BaseName = $"{TracedMethods.Count + 1:D4}_{SanitizeFileName(method.FullName)}" };
				TracedMethods.Add(method, files);
			}

			return files;
		}
	}

	private void WriteManifest(MosaCompiler compiler)
	{
		var sb = new StringBuilder();

		sb.AppendLine("MOSA Trace Harness - run manifest");
		sb.AppendLine($"Date (UTC): {DateTime.UtcNow:yyyy-MM-dd HH:mm:ss}");
		sb.AppendLine($"Platform: {compiler.MosaSettings.Platform}");
		sb.AppendLine($"Optimization Level: {OptimizationLevel.GetDescription(compiler.MosaSettings)}");
		sb.AppendLine($"Input file(s): {string.Join(", ", compiler.MosaSettings.SourceFiles)}");
		sb.AppendLine($"Trace filter(s): {string.Join(", ", TraceFilters)}");
		sb.AppendLine();

		foreach (var entry in TracedMethods)
		{
			sb.AppendLine($"Method: {entry.Key.FullName}");
			sb.AppendLine($"Files: {entry.Value.BaseName}.stages.txt / .transforms.txt / .debug.txt");
			sb.AppendLine($"Stages traced ({entry.Value.StageNames.Count}):");

			for (var i = 0; i < entry.Value.StageNames.Count; i++)
			{
				sb.AppendLine($"  {i + 1,2}. {entry.Value.StageNames[i]}");
			}

			sb.AppendLine();
		}

		File.WriteAllText(Path.Combine(TraceDirectory, "manifest.txt"), sb.ToString());
	}

	private static string SanitizeFileName(string name)
	{
		var sb = new StringBuilder(name.Length);

		foreach (var c in name)
		{
			sb.Append(char.IsLetterOrDigit(c) || c is '.' or '-' or '_' ? c : '_');
		}

		var result = sb.ToString();

		if (result.Length > 140)
		{
			// FNV-1a hash suffix keeps truncated names unique and stable across runs.
			uint hash = 2166136261;
			foreach (var c in name)
			{
				hash = (hash ^ c) * 16777619;
			}

			result = result[..130] + "_" + hash.ToString("X8");
		}

		return result;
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

	#endregion Private Methods
}
