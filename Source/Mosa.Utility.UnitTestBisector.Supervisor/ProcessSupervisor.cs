// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Diagnostics;
using System.Text.Json;
using Mosa.Utility.Configuration;

namespace Mosa.Utility.UnitTestBisector.Supervisor;

internal sealed partial class ProcessSupervisor
{
	private const int RestartDelayMs = 1000;
	private const int WorkerContinueExitCode = 2;
	private const int MaxContinueWithoutProgress = 10;

	private const string OptionBisectWorkerIteration = "-bisect-worker-iteration";
	private const string OptionBisectState = "-bisect-state";

	// Options stripped from the forwarded arguments. Options in BisectValueOptions
	// also consume the token that follows them; the rest are value-less flags.
	private static readonly HashSet<string> BisectOptions = new(StringComparer.Ordinal)
	{
		"-bisect-worker-iteration",
		"-bisect-state",
		"-bisect-max-restarts",
		"-bisect-timeout-minutes",
		"-bisect-working-dir",
		"-bisect-reset"
	};

	private static readonly HashSet<string> BisectValueOptions = new(StringComparer.Ordinal)
	{
		"-bisect-state",
		"-bisect-max-restarts",
		"-bisect-timeout-minutes",
		"-bisect-working-dir"
	};

	private readonly Stopwatch Stopwatch = new();
	private readonly MosaSettings MosaSettings = new();

	private string[] args;
	private int restartCount;
	private int continueWithoutProgressCount;

	public ProcessSupervisor()
	{
	}

	public int Start(string[] args)
	{
		this.args = args;
		Stopwatch.Start();

		MosaSettings.SetDefaultSettings();
		MosaSettings.LoadAppLocations();
		SetDefaultSettings();
		MosaSettings.LoadArguments(args);
		MosaSettings.NormalizeSettings();
		MosaSettings.ResolveDefaults();
		MosaSettings.ResolveFileAndPathSettings();
		MosaSettings.AddStandardPlugs();
		MosaSettings.ExpandSearchPaths();

		if (MosaSettings.BisectorMaxRestarts < 0)
			MosaSettings.BisectorMaxRestarts = 0;

		if (MosaSettings.BisectorTimeoutMinutes < 0)
			MosaSettings.BisectorTimeoutMinutes = 0;

		var targetArguments = BuildTargetArguments(MosaSettings.BisectorStateFile);
		var supervisorIteration = 0;

		if (MosaSettings.BisectorResetState && File.Exists(MosaSettings.BisectorStateFile))
			File.Delete(MosaSettings.BisectorStateFile);

		OutputStatus("Supervisor started");
		OutputStatus($"Target Arguments: {targetArguments}");

		if (MosaSettings.BisectorMaxRestarts == 0)
			OutputStatus("WARNING: -bisect-max-restarts 0 means unlimited restarts.");

		if (MosaSettings.BisectorTimeoutMinutes == 0)
			OutputStatus("WARNING: no worker timeout set (-bisect-timeout-minutes 0). A hung worker will hang the supervisor.");
		else
			OutputStatus($"Worker timeout: {MosaSettings.BisectorTimeoutMinutes} minute(s) per iteration.");

		StateSnapshot? previous = null;

		while (true)
		{
			supervisorIteration++;
			OutputStatus($"Supervisor Iteration: {supervisorIteration}");

			var before = ReadStateSnapshot(MosaSettings.BisectorStateFile, $"Supervisor iteration {supervisorIteration} pre-launch state");
			if (before.Found && before.Completed)
			{
				if (before.LastExitCode != 0)
				{
					OutputStatus($"State indicates completed=true but with a non-zero last exit code {before.LastExitCode} ({before.LastExitKind}). Exiting supervisor with that code.");
					return before.LastExitCode;
				}

				OutputStatus("State indicates completed=true before launch. Exiting supervisor.");
				return 0;
			}

			using var process = StartTarget(MosaSettings.BisectorApp, targetArguments);

			var timedOut = false;
			if (MosaSettings.BisectorTimeoutMinutes > 0)
			{
				if (!process.WaitForExit(MosaSettings.BisectorTimeoutMinutes * 60 * 1000))
				{
					timedOut = true;
					OutputStatus($"worker-timeout after {MosaSettings.BisectorTimeoutMinutes} minutes. Killing process tree.");
					process.Kill(entireProcessTree: true);
					process.WaitForExit();
				}
			}
			else
			{
				process.WaitForExit();
			}

			var exitCode = timedOut ? 1 : process.ExitCode;

			var after = ReadStateSnapshot(MosaSettings.BisectorStateFile, $"Supervisor iteration {supervisorIteration} post-exit state");

			// Progress resets the abnormal-restart budget and the continue guard.
			if (previous.HasValue && after.Found && previous.Value.Found
				&& (after.NextIndex > previous.Value.NextIndex || after.TotalIterationCount > previous.Value.TotalIterationCount))
			{
				restartCount = 0;
			}

			if (!timedOut)
			{
				if (after.Found && after.Completed)
				{
					if (after.LastExitCode != 0)
					{
						OutputStatus($"State indicates completed=true but with a non-zero last exit code {after.LastExitCode} ({after.LastExitKind}). Exiting supervisor with that code.");
						return after.LastExitCode;
					}

					if (exitCode != 0)
						OutputStatus($"WARNING: target exited with non-zero code {exitCode} but state reports completed=true. Treating as complete.");

					OutputStatus("completed-from-state");
					return 0;
				}

				if (exitCode == WorkerContinueExitCode)
				{
					var progressed = previous.HasValue && after.Found && previous.Value.Found
						&& (after.NextIndex > previous.Value.NextIndex
							|| after.TotalIterationCount > previous.Value.TotalIterationCount
							|| after.IterationNumber > previous.Value.IterationNumber);

					if (progressed)
					{
						continueWithoutProgressCount = 0;
					}
					else
					{
						continueWithoutProgressCount++;
						if (continueWithoutProgressCount > MaxContinueWithoutProgress)
						{
							OutputStatus("Worker is returning continue without making progress. Exiting supervisor.");
							return 1;
						}
					}

					previous = after;
					OutputStatus("continue-iteration");
					continue;
				}

				if (exitCode == 0)
				{
					OutputStatus("Target exited 0 but state is not completed. Treating as abnormal exit.");
				}
				else if (after.Found && string.Equals(after.LastExitKind, "Failure", StringComparison.Ordinal))
				{
					OutputStatus($"abnormal-exit-code: {exitCode}");
					OutputStatus("State indicates a terminal failure (non-retriable). Exiting supervisor.");
					return exitCode;
				}
			}
			else
			{
				OutputStatus($"abnormal-exit-code: {exitCode} (worker timeout)");
			}

			previous = after;

			var verifiedExitCode = !after.Found || after.LastExitCode == 0 || after.LastExitCode == exitCode;
			if (verifiedExitCode)
			{
				OutputStatus($"abnormal-exit-code: {exitCode}");
			}
			else
			{
				OutputStatus($"WARNING: abnormal exit code mismatch. Process={exitCode}, State={after.LastExitCode} ({after.LastExitKind})");
				OutputStatus($"abnormal-exit-code: {exitCode}");
			}

			restartCount++;
			OutputStatus($"abnormal-exit-retry (restart #{restartCount})");

			if (MosaSettings.BisectorMaxRestarts > 0 && restartCount > MosaSettings.BisectorMaxRestarts)
			{
				OutputStatus("Maximum restart count reached. Exiting supervisor.");
				return exitCode;
			}

			Thread.Sleep(RestartDelayMs);
		}
	}

	private void SetDefaultSettings()
	{
		if (string.IsNullOrEmpty(MosaSettings.BisectorStateFile))
			MosaSettings.BisectorStateFile = "%DEFAULT%";

		MosaSettings.BisectorWorkerIteration = true;
	}

	private string BuildTargetArguments(string stateFile)
	{
		var forwarded = new List<string>();

		for (var i = 0; i < args.Length; i++)
		{
			var arg = args[i];

			if (BisectOptions.Contains(arg))
			{
				if (BisectValueOptions.Contains(arg))
					i++;    // also skip the option's value

				continue;
			}

			forwarded.Add(QuoteIfNeeded(arg));
		}

		if (MosaSettings.BisectorWorkerIteration)
			forwarded.Add(OptionBisectWorkerIteration);

		forwarded.Add(OptionBisectState);
		forwarded.Add(QuoteIfNeeded(stateFile));

		return string.Join(" ", forwarded);
	}

	private static string QuoteIfNeeded(string arg)
	{
		if (arg.Contains(' '))
			return $"\"{arg.Replace("\"", "\\\"")}" + "\"";

		return arg;
	}

	private StateSnapshot ReadStateSnapshot(string stateFile, string context)
	{
		if (!File.Exists(stateFile))
			return new StateSnapshot(false, false, 0, 0, 0, 0, "Unknown", 0, null, 0, null);

		try
		{
			var content = File.ReadAllText(stateFile);
			using var jsonDocument = JsonDocument.Parse(content);
			var root = jsonDocument.RootElement;

			var completed = ReadBoolean(root, "Completed");
			var iterationNumber = ReadInt32(root, "IterationNumber");
			var totalIterations = ReadInt32(root, "TotalIterationCount");
			var passCount = ReadInt32(root, "PassCount");
			var nextIndex = ReadInt32(root, "NextIndex");
			var lastExitKind = ReadString(root, "LastExitKind") ?? "Unknown";
			var lastExitCode = ReadInt32(root, "LastExitCode");
			var stageName = ReadString(root, "StageName");
			var plan = ReadInt32(root, "Plan");
			var unitTestFilter = ReadString(root, "UnitTestFilter");

			return new StateSnapshot(true, completed, iterationNumber, totalIterations, passCount, nextIndex, lastExitKind, lastExitCode, stageName, plan, unitTestFilter);
		}
		catch (Exception ex)
		{
			OutputStatus($"WARNING: failed to read state file ({context}): {ex.Message}");
			return new StateSnapshot(false, false, 0, 0, 0, 0, "Unknown", 0, null, 0, null);
		}
	}

	private static bool ReadBoolean(JsonElement root, string propertyName)
	{
		if (!root.TryGetProperty(propertyName, out var value))
			return false;

		if (value.ValueKind == JsonValueKind.True)
			return true;

		if (value.ValueKind == JsonValueKind.False)
			return false;

		return false;
	}

	private static string ReadString(JsonElement root, string propertyName)
	{
		if (!root.TryGetProperty(propertyName, out var value))
			return null;

		if (value.ValueKind == JsonValueKind.String)
			return value.GetString();

		return null;
	}

	private static int ReadInt32(JsonElement root, string propertyName)
	{
		if (!root.TryGetProperty(propertyName, out var value))
			return 0;

		if (value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out var number))
			return number;

		return 0;
	}

	private Process StartTarget(string targetPath, string targetArguments)
	{
		if (string.IsNullOrEmpty(targetPath))
			throw new InvalidOperationException("UnitTestBisector executable not found. Build Mosa.Utility.UnitTestBisector and place it next to the supervisor, in the current directory, in ..\\bin, or on PATH.");

		var isDll = targetPath.EndsWith(".dll", StringComparison.OrdinalIgnoreCase);

		var startInfo = new ProcessStartInfo
		{
			FileName = isDll ? "dotnet" : targetPath,
			Arguments = isDll ? $"{QuoteIfNeeded(targetPath)} {targetArguments}" : targetArguments,
			UseShellExecute = false,
		};

		if (!string.IsNullOrEmpty(MosaSettings.BisectorWorkingDirectory))
			startInfo.WorkingDirectory = MosaSettings.BisectorWorkingDirectory;

		var process = Process.Start(startInfo);
		if (process == null)
			throw new InvalidOperationException($"Failed to start target: {targetPath}");

		TryEnableAllProcessors(process);

		OutputStatus($"Target started (PID: {process.Id})");
		return process;
	}

	private static void TryEnableAllProcessors(Process process)
	{
		if (!OperatingSystem.IsWindows() && !OperatingSystem.IsLinux())
			return;

		try
		{
			var maxBits = IntPtr.Size * 8;
			var processorCount = Math.Max(1, Math.Min(Environment.ProcessorCount, maxBits));

			long mask;
			if (processorCount >= 63)
				mask = long.MaxValue;
			else
				mask = (1L << processorCount) - 1;

			process.ProcessorAffinity = (IntPtr)mask;
		}
		catch
		{
		}
	}

	private void OutputStatus(string status)
	{
		Console.WriteLine($"{Stopwatch.Elapsed.TotalSeconds:00.00} | [Supervisor] {status}");
	}
}
