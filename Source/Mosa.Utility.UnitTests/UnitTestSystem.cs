// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Diagnostics;
using System.Net;
using System.Reflection;
using Mosa.Compiler.Framework;
using Mosa.Compiler.Framework.Stages;
using Mosa.Utility.Configuration;

namespace Mosa.Utility.UnitTests;

public class UnitTestSystem
{
	#region Data

	private readonly Stopwatch Stopwatch = new();
	private readonly MosaSettings MosaSettings = new();

	#endregion Data

	public int Start(string[] args)
	{
		try
		{
			Stopwatch.Start();
			var arguments = args.ToList();
			IPEndPoint physicalEndpoint = null;
			var physicalIndex = arguments.IndexOf("-physical-tcp");
			if (physicalIndex >= 0)
			{
				if (arguments.LastIndexOf("-physical-tcp") != physicalIndex || physicalIndex + 2 >= arguments.Count ||
					!IPAddress.TryParse(arguments[physicalIndex + 1], out var address) || !IPAddress.IsLoopback(address) ||
					!ushort.TryParse(arguments[physicalIndex + 2], out var port) || port == 0 || !arguments.Contains("-image"))
				{
					OutputStatus("ERROR: -physical-tcp requires a loopback IP, TCP port, and explicit -image path.");
					return 1;
				}
				physicalEndpoint = new IPEndPoint(address, port);
				arguments.RemoveRange(physicalIndex, 3);
			}
			string stageAssembly = null;
			string stageName = null;
			var stageIndex = arguments.IndexOf("-ir-stage");
			if (stageIndex >= 0)
			{
				if (stageIndex + 2 >= arguments.Count || arguments.LastIndexOf("-ir-stage") != stageIndex || arguments[stageIndex + 1].StartsWith('-') || arguments[stageIndex + 2].StartsWith('-'))
				{
					OutputStatus("ERROR: -ir-stage requires an assembly path and a stage type name.");
					return 1;
				}

				stageAssembly = arguments[stageIndex + 1];
				stageName = arguments[stageIndex + 2];
				arguments.RemoveRange(stageIndex, 3);
			}

			MosaSettings.LoadArguments(arguments.ToArray());
			UnitTestRunner.ValidatePlatform(MosaSettings);

			OutputStatus("Discovering Unit Tests...");

			var discoveredUnitTests = UnitTestRunner.Discover(MosaSettings.UnitTestFilter, MosaSettings.UnitTestFuzzy);

			OutputStatus($"Found Tests: {discoveredUnitTests.Count} in {Stopwatch.ElapsedMilliseconds / 1000.0:F2} secs");
			if (discoveredUnitTests.Count == 0)
			{
				OutputStatus("ERROR: No unit tests matched the requested filter.");
				return 1;
			}

			if (string.Equals(MosaSettings.Platform, "ARM32", StringComparison.OrdinalIgnoreCase) || string.Equals(MosaSettings.Platform, "ARM64", StringComparison.OrdinalIgnoreCase))
				UnitTestRunner.ValidateARMSelection(discoveredUnitTests, MosaSettings.Platform);

			Func<CompilerHooks> hooksFactory = null;
			var directIrReplacements = 0;
			if (stageAssembly != null)
			{
				var methods = discoveredUnitTests.Select(test => test.MethodInfo).Distinct().ToList();
				if (methods.Count != 1)
				{
					OutputStatus("ERROR: -ir-stage requires a filter selecting exactly one test method.");
					return 1;
				}

				var stageType = Assembly.LoadFrom(Path.GetFullPath(stageAssembly)).GetType(stageName, throwOnError: true);
				if (!typeof(DirectIRTestStage).IsAssignableFrom(stageType) || stageType.IsAbstract || stageType.GetConstructor(Type.EmptyTypes) == null)
				{
					OutputStatus("ERROR: IR stage must be a non-abstract DirectIRTestStage with a public parameterless constructor.");
					return 1;
				}

				var selected = methods[0];
				var target = selected.DeclaringType.FullName + "::" + selected.Name + "("
					+ string.Join(", ", selected.GetParameters().Select(parameter => parameter.ParameterType.FullName))
					+ "):" + selected.ReturnType.FullName;
				hooksFactory = () => new CompilerHooks
				{
					ExtendMethodCompilerPipeline = (pipeline, settings) =>
					{
						var stage = (DirectIRTestStage)Activator.CreateInstance(stageType);
						stage.Configure(target, () => Interlocked.Increment(ref directIrReplacements));

						if (stage.AfterParameterPromotion && settings.BasicOptimizations)
							pipeline.InsertAfterFirst<ParameterPromotionStage>(stage);
						else
							pipeline.InsertAfterFirst<CILDecoderStage>(stage);
					}
				};
				OutputStatus($"Direct IR stage: {stageName} for {target}.");
			}

			OutputStatus("Starting Unit Test Engine...");

			using var unitTestEngine = new UnitTestEngine(MosaSettings, OutputStatus, hooksFactory, physicalEndpoint);

			if (unitTestEngine.IsAborted)
			{
				OutputStatus("ERROR: Compilation aborted!");
				return 1;
			}

			if (stageAssembly != null && Volatile.Read(ref directIrReplacements) == 0)
			{
				unitTestEngine.Terminate();
				OutputStatus("ERROR: Direct IR test stage was not applied to the selected method.");
				return 1;
			}

			var executeStart = Stopwatch.ElapsedMilliseconds;

			var unitTests = UnitTestRunner.Run(unitTestEngine, discoveredUnitTests);

			var elapse = Stopwatch.ElapsedMilliseconds;

			OutputStatus($"Unit Testing: {(elapse - executeStart) / 1000.0:F2} secs");

			unitTestEngine.Terminate();

			var failures = 0;
			var passed = 0;
			var skipped = 0;
			var incomplete = 0;

			foreach (var unitTest in unitTests)
			{
				switch (unitTest.Status)
				{
					case UnitTestStatus.Passed: passed++; break;
					case UnitTestStatus.Skipped: skipped++; break;
					case UnitTestStatus.Pending: incomplete++; break;
					case UnitTestStatus.FailedByCrash:
					case UnitTestStatus.Failed:
						failures++;
						OutputStatus(UnitTestSerializer.FormatUnitTestResult(unitTest));
						break;
				}
			}

			OutputStatus("Unit Test Results:");
			OutputStatus($"  Passed:     {passed}");
			OutputStatus($"  Skipped:    {skipped}");
			OutputStatus($"  Incomplete: {incomplete}");
			OutputStatus($"  Failures:   {failures}");
			OutputStatus($"  Total:      {passed + skipped + failures + incomplete}");

			if (unitTestEngine.IsAborted)
			{
				OutputStatus("ERROR: Unit tests aborted due to failures!");
				return 1;
			}

			if (failures + incomplete == 0)
			{
				OutputStatus("All unit tests passed successfully!");
				return 0;
			}
			else
			{
				OutputStatus("ERROR: Failures occurred in the unit tests!");
				return failures + incomplete;
			}
		}
		catch (Exception ex)
		{
			OutputStatus($"Exception: {ex.Message}");
			OutputStatus($"Exception: {ex.StackTrace}");
			return 1;
		}
	}

	private void OutputStatus(string status)
	{
		Console.WriteLine($"{Stopwatch.Elapsed.TotalSeconds:00.00} | {status}");
	}
}
