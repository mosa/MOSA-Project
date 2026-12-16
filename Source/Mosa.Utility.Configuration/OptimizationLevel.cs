// Copyright (c) MOSA Project. Licensed under the New BSD License.

namespace Mosa.Utility.Configuration;

public static class OptimizationLevel
{
	public static string GetDescription(MosaSettings settings)
	{
		ArgumentNullException.ThrowIfNull(settings);

		foreach (var name in new[] { "-o0", "-o1", "-o2", "-o3", "-o4", "-o5", "-o6", "-o7", "-o8", "-o9", "-oNone", "-oSize", "-oFast" })
		{
			var preset = new MosaSettings();
			preset.SetDefaultSettings();
			preset.LoadArguments(new[] { name });

			if (Matches(settings, preset))
				return name;
		}

		return "Custom";
	}

	private static bool Matches(MosaSettings settings, MosaSettings preset)
	{
		return settings.BasicOptimizations == preset.BasicOptimizations
			&& settings.SSA == preset.SSA
			&& settings.ValueNumbering == preset.ValueNumbering
			&& settings.SparseConditionalConstantPropagation == preset.SparseConditionalConstantPropagation
			&& settings.Devirtualization == preset.Devirtualization
			&& settings.LongExpansion == preset.LongExpansion
			&& settings.PlatformOptimizations == preset.PlatformOptimizations
			&& settings.InlineMethods == preset.InlineMethods
			&& settings.InlineExplicit == preset.InlineExplicit
			&& settings.LoopInvariantCodeMotion == preset.LoopInvariantCodeMotion
			&& settings.BitTracker == preset.BitTracker
			&& settings.LoopRangeTracker == preset.LoopRangeTracker
			&& settings.LoopStrengthReduction == preset.LoopStrengthReduction
			&& settings.TwoPassOptimization == preset.TwoPassOptimization
			&& settings.InlineMaximum == preset.InlineMaximum
			&& settings.InlineAggressiveMaximum == preset.InlineAggressiveMaximum
			&& settings.OptimizationScanWindow == preset.OptimizationScanWindow
			&& settings.ReduceCodeSize == preset.ReduceCodeSize
			&& (settings.InlineAggressive == null || settings.InlineAggressive.Count == 0)
			&& (settings.InlineExclude == null || settings.InlineExclude.Count == 0);
	}
}
